using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/min-text</c> as this assembly consumes it: the committed display list and
/// the committed FS-06 §11.6 handoff — <c>font-0.handoff.json</c> plus the subset bytes it names —
/// read back into the <see cref="PdfFontPayload"/> the emitter is fed, exactly as
/// <c>Rendlio.Engine</c> would hand it over.
/// </summary>
/// <remarks>
/// <para>
/// <b>This assembly reads the handoff; it never derives it.</b> The fixture's input is produced by
/// <c>tests/Rendlio.Text.Tests/MinTextRecipe.cs</c> — the recipe shaped and subset by the shipped
/// FS-06 stages over the bundled Carlito — and committed beside the fixture, because the code that
/// derives a handoff is <c>Rendlio.Text</c>'s and this assembly may not reference it:
/// <c>Fs07ContractSignatureTests</c> proves ADR-001's claim that a second <c>IPdfEmitter</c> is
/// writable against nothing above stage 6 by asserting that the assembly holding one reaches nothing
/// above stage 6. So the seam is crossed here the way it is crossed in the engine: a payload
/// arrives, and what this side does with it is FS-07 §4.
/// </para>
/// <para>
/// <b>Two files, one handoff.</b> The JSON names the bytes' file and their SHA-256, and
/// <see cref="Load"/> refuses a pair that disagree — a subset regenerated without its JSON, or the
/// reverse, would otherwise be played as a handoff FS-06 never produced. The maps are read into
/// <see cref="SortedDictionary{TKey, TValue}"/> so they enumerate ascending by gid, which is the
/// order FS-06 §11.6 hands them over in and the order <see cref="PdfEmbeddedFont"/> checks for.
/// </para>
/// <para>
/// <b>The metadata is every PDF fixture's.</b> <see cref="PdfEmission.DeterministicMeta"/> — FS-07
/// §8.1's instant in both dates, §9's Producer and Creator at the pinned engine version, and the
/// stand-in document id that type's remarks describe — so the fixture's own tests and the double-run
/// gate, which discovers the fixture by its <c>input.ir.json</c>, emit one and the same document.
/// </para>
/// </remarks>
internal static class MinTextFixture
{
    /// <summary>The fixture id.</summary>
    internal const string Id = SpecFixtures.MinText;

    /// <summary>The family the recipe draws with — FS-06 §2's bundled Carlito.</summary>
    internal const string Family = "Carlito";

    /// <summary>The document title, <c>IrMeta.Title</c>, which FS-07 §9's first rule writes verbatim.</summary>
    internal const string Title = "Minimal text";

    /// <summary>The SHA-256 of the empty input, as every emitter fixture's <c>meta.sourceSha256</c> spells it.</summary>
    internal const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>FS-06 §11.6's handoff for <c>fonts[0]</c>, minus the bytes, as the producer commits it.</summary>
    internal const string HandoffFile = "font-0.handoff.json";

    /// <summary>The index, among the page's text ops, of the run whose last glyph carries the <c>dx</c>.</summary>
    internal const int LigatureRun = 1;

    /// <summary>The index, among the page's text ops, of the run whose middle glyph carries the <c>dy</c>.</summary>
    internal const int RaisedRun = 2;

    /// <summary>The fixture loaded once per test process.</summary>
    internal static Built Shared => SharedOnce.Value;

    private static readonly Lazy<Built> SharedOnce = new(Load);

    /// <summary>Reads the committed input and handoff.</summary>
    /// <returns>The loaded fixture.</returns>
    /// <exception cref="InvalidOperationException">The handoff JSON and the subset file disagree.</exception>
    internal static Built Load()
    {
        DocumentIr document = IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(SpecFixtures.MinTextInput));

        using var handoff = JsonDocument.Parse(SpecFixtures.ReadAllBytes(Id + "/" + HandoffFile));
        JsonElement root = handoff.RootElement;

        int fontId = root.GetProperty("irFontId").GetInt32();
        string subsetFile = root.GetProperty("subsetFile").GetString()
            ?? throw new InvalidOperationException(HandoffFile + " names no subsetFile.");
        byte[] subsetBytes = SpecFixtures.ReadAllBytes(Id + "/" + subsetFile);

        string digest = Convert.ToHexString(SHA256.HashData(subsetBytes)).ToLowerInvariant();
        string stated = root.GetProperty("subsetSha256").GetString() ?? string.Empty;
        if (!string.Equals(digest, stated, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{HandoffFile} states subsetSha256 {stated} but {subsetFile} hashes to {digest}: the two "
                + "halves of the handoff were regenerated apart. Regenerate both with RENDLIO_WRITE_FIXTURES=1 "
                + "through tests/Rendlio.Text.Tests' MinTextRecipeTests.");
        }

        ushort[] usedGids = [.. root.GetProperty("usedGids").EnumerateArray().Select(static gid => (ushort)gid.GetInt32())];

        var advances = new SortedDictionary<ushort, ushort>();
        foreach (JsonProperty entry in root.GetProperty("gidToAdvance").EnumerateObject())
        {
            advances[ushort.Parse(entry.Name, CultureInfo.InvariantCulture)] = (ushort)entry.Value.GetInt32();
        }

        var unicode = new SortedDictionary<ushort, string>();
        foreach (JsonProperty entry in root.GetProperty("gidToUnicode").EnumerateObject())
        {
            unicode[ushort.Parse(entry.Name, CultureInfo.InvariantCulture)] = entry.Value.GetString() ?? string.Empty;
        }

        var payload = new PdfFontPayload(
            subsetBytes,
            root.GetProperty("subsetTag").GetString() ?? string.Empty,
            usedGids,
            unicode,
            advances,
            (ushort)root.GetProperty("unitsPerEm").GetInt32(),
            (ushort)root.GetProperty("glyphCount").GetInt32());

        return new Built(document, fontId, payload, new Dictionary<int, PdfFontPayload> { [fontId] = payload });
    }

    /// <summary>FS-07 §1's document metadata for the fixture — the derivation every PDF fixture shares.</summary>
    /// <param name="built">The fixture.</param>
    /// <returns>The metadata.</returns>
    internal static PdfDocMeta Meta(Built built) => PdfEmission.DeterministicMeta(built.Document);

    /// <summary>Plays the fixture through the shipped emitter.</summary>
    /// <param name="built">The fixture.</param>
    /// <returns>The document bytes.</returns>
    internal static byte[] Pdf(Built built)
    {
        using var emitter = new PdfSharpEmitter(built.Document);
        return IrPlayback.Play(built.Document, emitter, Meta(built), PdfProfile.Pdf17, built.Payloads);
    }

    /// <summary>Plays the fixture through the content-stream harness, for the readable golden.</summary>
    /// <param name="built">The fixture.</param>
    /// <returns>The one page's operator text.</returns>
    internal static string ContentStream(Built built)
    {
        using var emitter = new ContentStreamEmitter(PdfExtGStateTable.Collect(built.Document));
        IrPlayback.Play(built.Document, emitter, Meta(built), PdfProfile.Pdf17, built.Payloads);
        return emitter.SinglePage();
    }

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
        built.Payload.GlyphCount);

    /// <summary>The page's text ops, in paint order.</summary>
    /// <param name="built">The fixture.</param>
    /// <returns>The runs.</returns>
    internal static IReadOnlyList<IrTextOp> Runs(Built built) => [.. built.Document.Pages[0].Ops.OfType<IrTextOp>()];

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
