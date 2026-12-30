using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// A committed FS-06 §11.6 handoff — <c>font-N.handoff.json</c> plus the subset bytes it names —
/// read back into the <see cref="PdfFontPayload"/> the emitter is fed, exactly as
/// <c>Rendlio.Engine</c> would hand it over.
/// </summary>
/// <remarks>
/// <para>
/// <b>This assembly reads a handoff; it never derives one.</b> The producing code is
/// <c>Rendlio.Text</c>'s and this assembly may not reference it:
/// <c>Fs07ContractSignatureTests</c> proves ADR-001's claim that a second <c>IPdfEmitter</c> is
/// writable against nothing above stage 6 by asserting that the assembly holding one reaches
/// nothing above stage 6. So the seam is crossed here the way it is crossed in the engine: a
/// payload arrives, and what this side does with it is FS-07 §4.
/// </para>
/// <para>
/// <b>Two files, one handoff.</b> The JSON names the bytes' file and their SHA-256, and
/// <see cref="Load"/> refuses a pair that disagree — a subset regenerated without its JSON, or the
/// reverse, would otherwise be played as a handoff FS-06 never produced. The maps are read into
/// <see cref="SortedDictionary{TKey, TValue}"/> so they enumerate ascending by gid, which is the
/// order FS-06 §11.6 hands them over in and the order <see cref="PdfEmbeddedFont"/> checks for.
/// </para>
/// </remarks>
internal static class CommittedHandoff
{
    /// <summary>Reads one fixture's committed handoff.</summary>
    /// <param name="fixtureId">The fixture the two files live under.</param>
    /// <param name="handoffFile">The JSON file's name, relative to the fixture directory.</param>
    /// <param name="regenerateWith">
    /// The producer a mismatch message names — the test in <c>tests/Rendlio.Text.Tests</c> that
    /// writes both halves under <c>RENDLIO_WRITE_FIXTURES=1</c>.
    /// </param>
    /// <returns>The IR font id the handoff belongs to, and the payload.</returns>
    /// <exception cref="InvalidOperationException">The handoff JSON and the subset file disagree.</exception>
    internal static (int FontId, PdfFontPayload Payload) Load(
        string fixtureId,
        string handoffFile,
        string regenerateWith)
    {
        using var handoff = JsonDocument.Parse(SpecFixtures.ReadAllBytes(fixtureId + "/" + handoffFile));
        JsonElement root = handoff.RootElement;

        int fontId = root.GetProperty("irFontId").GetInt32();
        string subsetFile = root.GetProperty("subsetFile").GetString()
            ?? throw new InvalidOperationException(handoffFile + " names no subsetFile.");
        byte[] subsetBytes = SpecFixtures.ReadAllBytes(fixtureId + "/" + subsetFile);

        string digest = Convert.ToHexString(SHA256.HashData(subsetBytes)).ToLowerInvariant();
        string stated = root.GetProperty("subsetSha256").GetString() ?? string.Empty;
        if (!string.Equals(digest, stated, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{handoffFile} states subsetSha256 {stated} but {subsetFile} hashes to {digest}: the two "
                + "halves of the handoff were regenerated apart. Regenerate both with RENDLIO_WRITE_FIXTURES=1 "
                + $"through {regenerateWith}.");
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
            (ushort)root.GetProperty("glyphCount").GetInt32(),
            SyntheticStyle.None,
            Facts(root.GetProperty("descriptor")));

        return (fontId, payload);
    }

    private static FontDescriptorFacts Facts(JsonElement descriptor)
    {
        int Of(string name) => descriptor.GetProperty(name).GetInt32();
        return new FontDescriptorFacts(
            descriptor.GetProperty("isCff").GetBoolean(),
            Of("xMin"),
            Of("yMin"),
            Of("xMax"),
            Of("yMax"),
            descriptor.GetProperty("italicAngle").GetDouble(),
            Of("ascent"),
            Of("descent"),
            descriptor.GetProperty("capHeight").ValueKind == JsonValueKind.Null ? null : Of("capHeight"),
            Of("stemV"));
    }
}
