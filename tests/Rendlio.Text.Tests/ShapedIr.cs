using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// Wraps FS-06 §6's ops in the smallest <see cref="DocumentIr"/> the canonical serializer will
/// take, so a shaping result can be compared as bytes.
/// </summary>
/// <remarks>
/// <para>
/// FS-08 §6's canonical serializer is the only IR serializer (CONTRIBUTING.md hard rules), and it
/// serializes documents rather than ops — so a golden over shaped runs, and a determinism
/// double-run over them, both need a document to put them in. Everything outside
/// <see cref="IrPage.Ops"/> here is a <b>carrier</b> and none of it is a claim:
/// </para>
/// <list type="bullet">
/// <item>
/// the page is <see cref="IrValidator.MinPageSidePt"/> square — the smallest the IR admits, chosen
/// precisely so it cannot be mistaken for a page FS-03 computed, since FS-03 owns page geometry and
/// is not merged;
/// </item>
/// <item>
/// <c>meta.sourceSha256</c> is the digest of the empty byte string, because these runs read no
/// workbook — the same constant, for the same reason, as <c>ResolverRun</c>'s;
/// </item>
/// <item>
/// <c>fonts[]</c> is the resolver's own table, which is not a carrier: <c>IrTextOp.FontId</c>
/// indexes it and FS-08 §7 rejects a document whose ids do not resolve.
/// </item>
/// </list>
/// </remarks>
internal static class ShapedIr
{
    /// <summary>SHA-256 of the empty byte string — the carrier digest.</summary>
    internal const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>The engine version the carrier declares.</summary>
    internal const string CarrierEngineVersion = "0.0.0";

    /// <summary>Builds the carrier document around one or more shaped segments.</summary>
    /// <param name="fonts">The resolver whose faces the ops index.</param>
    /// <param name="lines">The shaped segments, whose ops go on the one page in order.</param>
    /// <returns>The document.</returns>
    internal static DocumentIr Document(FontResolver fonts, params ShapedLine[] lines)
    {
        List<IrOp> ops = [];
        foreach (ShapedLine line in lines)
        {
            ops.AddRange(line.Ops);
        }

        return new DocumentIr(
            IrJson.IrVersion,
            new IrMeta(CarrierEngineVersion, EmptySha256, Deterministic: true, Title: null),
            fonts.ToIrFonts(),
            [],
            [new IrPage(IrValidator.MinPageSidePt, IrValidator.MinPageSidePt, ops)]);
    }

    /// <summary>Serializes the carrier document to canonical IR bytes (FS-08 §6).</summary>
    /// <param name="fonts">The resolver whose faces the ops index.</param>
    /// <param name="lines">The shaped segments.</param>
    /// <returns>The canonical bytes — UTF-8, no BOM, LF endings, one trailing LF.</returns>
    internal static byte[] Canonical(FontResolver fonts, params ShapedLine[] lines) =>
        IrJson.WriteUtf8(Document(fonts, lines));
}
