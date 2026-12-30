using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/a2b-notdef-tofu</c> as this assembly consumes it: the committed display
/// list and the committed FS-06 §11.6 handoff, read back into the <see cref="PdfFontPayload"/> the
/// emitter is fed — the shape <see cref="MinTextFixture"/> already uses, through the same
/// <see cref="CommittedHandoff"/> loader.
/// </summary>
/// <remarks>
/// The producer is <c>tests/Rendlio.Text.Tests/NotdefTofuRecipe.cs</c>, and it lives there for the
/// reason <c>PDF/min-text</c>'s does: the gids have to be the ones FS-06 §6 step 7's chain produces
/// for a character no available font covers, and only <c>Rendlio.Text</c> can produce them.
/// </remarks>
internal static class NotdefTofuFixture
{
    /// <summary>The fixture id.</summary>
    internal const string Id = SpecFixtures.A2bNotdefTofu;

    /// <summary>The family every run draws with — FS-06 §2's bundled Carlito, and §6.4's last resort.</summary>
    internal const string Family = "Carlito";

    /// <summary>The document title, <c>IrMeta.Title</c>, which FS-07 §9's first rule writes verbatim.</summary>
    internal const string Title = "Missing glyphs";

    /// <summary>FS-06 §11.6's handoff for <c>fonts[0]</c>, minus the bytes, as the producer commits it.</summary>
    internal const string HandoffFile = "font-0.handoff.json";

    /// <summary>The SHA-256 of the empty input, as every emitter fixture's <c>meta.sourceSha256</c> spells it.</summary>
    internal const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>
    /// How many glyphs of the page are gid 0 — the <c>{count}</c> W7002 carries, published by the
    /// producer's <c>NotdefTofuRecipe.MissingGlyphs</c> and asserted against the display list here.
    /// </summary>
    internal const int MissingGlyphs = 6;

    /// <summary>The index, among the page's text ops, of the run whose <b>middle</b> glyph is gid 0.</summary>
    internal const int MiddleRun = 0;

    /// <summary>The index of the run carrying a leading placeholder, an adjacent pair and a trailing one.</summary>
    internal const int MixedRun = 1;

    /// <summary>The index of the run that is nothing but a placeholder — the one that opens no text object.</summary>
    internal const int LonePlaceholderRun = 2;

    /// <summary>The fixture loaded once per test process.</summary>
    internal static Built Shared => SharedOnce.Value;

    private static readonly Lazy<Built> SharedOnce = new(Load);

    /// <summary>Reads the committed input and handoff.</summary>
    /// <returns>The loaded fixture.</returns>
    /// <exception cref="InvalidOperationException">The handoff JSON and the subset file disagree.</exception>
    internal static Built Load()
    {
        DocumentIr document = IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(SpecFixtures.A2bNotdefTofuInput));
        (int fontId, PdfFontPayload payload) = CommittedHandoff.Load(
            Id,
            HandoffFile,
            "tests/Rendlio.Text.Tests' NotdefTofuRecipeTests");

        return new Built(document, fontId, payload, new Dictionary<int, PdfFontPayload> { [fontId] = payload });
    }

    /// <summary>FS-07 §1's document metadata for the fixture — the derivation every PDF fixture shares.</summary>
    /// <param name="built">The fixture.</param>
    /// <returns>The metadata.</returns>
    internal static PdfDocMeta Meta(Built built) => PdfEmission.DeterministicMeta(built.Document);

    /// <summary>The embedded font FS-07 §4 derives from the fixture's handoff.</summary>
    /// <param name="built">The fixture.</param>
    /// <returns>The derived values.</returns>
    internal static PdfEmbeddedFont EmbeddedFont(Built built) => new(
        built.Document.Fonts.Single(font => font.Id == built.FontId),
        built.Payload.SubsetBytes,
        built.Payload.SubsetTag,
        built.Payload.UsedGids,
        built.Payload.GidToUnicode,
        built.Payload.GidToAdvance,
        built.Payload.UnitsPerEm,
        built.Payload.GlyphCount,
            SyntheticStyle.None, SyntheticFont.Facts);

    /// <summary>The page's text ops, in paint order.</summary>
    /// <param name="built">The fixture.</param>
    /// <returns>The runs.</returns>
    internal static IReadOnlyList<IrTextOp> Runs(Built built) => [.. built.Document.Pages[0].Ops.OfType<IrTextOp>()];

    /// <summary>Plays the fixture through the content-stream harness at one profile.</summary>
    /// <param name="built">The fixture.</param>
    /// <param name="profile">The profile — FS-07 §7 row 5's condition.</param>
    /// <returns>The one page's operator text.</returns>
    internal static string ContentStream(Built built, PdfProfile profile)
    {
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(built.Document));
        IrPlayback.Play(built.Document, emitter, Meta(built), profile, built.Payloads);
        return emitter.SinglePage();
    }

    /// <summary>Plays the fixture through the content-stream harness and returns the harness itself.</summary>
    /// <param name="built">The fixture.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="stream">The one page's operator text.</param>
    /// <returns>How many placeholders the emission drew.</returns>
    internal static int Placeholders(Built built, PdfProfile profile, out string stream)
    {
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(built.Document));
        IrPlayback.Play(built.Document, emitter, Meta(built), profile, built.Payloads);
        stream = emitter.SinglePage();
        return emitter.NotdefPlaceholders;
    }

    /// <summary>The loaded fixture.</summary>
    /// <param name="Document">The committed display list, read through the canonical reader.</param>
    /// <param name="FontId">The <c>fonts[]</c> id the handoff belongs to.</param>
    /// <param name="Payload">The handoff, as <c>Rendlio.Engine</c> would hand it over.</param>
    /// <param name="Payloads">The same, keyed as <see cref="IrPlayback.Play"/> takes it.</param>
    internal sealed record Built(
        DocumentIr Document,
        int FontId,
        PdfFontPayload Payload,
        IReadOnlyDictionary<int, PdfFontPayload> Payloads);
}
