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

    /// <summary>Builds the carrier document around one FS-06 §9 vertical stack.</summary>
    /// <remarks>
    /// A second overload rather than a conversion to <see cref="ShapedLine"/>, because the two are
    /// not the same thing in the one way that matters to a golden: a segment's ops are
    /// line-relative and a stack's are already in the caller's coordinates (FS-06 §9's
    /// <c>stackTop</c> and axis are inputs), so a shim that wrapped one as the other would put a
    /// translation nobody asked for between the shaper and the bytes.
    /// </remarks>
    /// <param name="fonts">The resolver whose faces the ops index.</param>
    /// <param name="stack">The shaped stack, whose ops go on the one page in stack order.</param>
    /// <returns>The document.</returns>
    internal static DocumentIr Document(FontResolver fonts, ShapedVerticalText stack) =>
        new(
            IrJson.IrVersion,
            new IrMeta(CarrierEngineVersion, EmptySha256, Deterministic: true, Title: null),
            fonts.ToIrFonts(),
            [],
            [new IrPage(IrValidator.MinPageSidePt, IrValidator.MinPageSidePt, [.. stack.Ops])]);

    /// <summary>Serializes one vertical stack's carrier document to canonical IR bytes.</summary>
    /// <param name="fonts">The resolver whose faces the ops index.</param>
    /// <param name="stack">The shaped stack.</param>
    /// <returns>The canonical bytes — UTF-8, no BOM, LF endings, one trailing LF.</returns>
    internal static byte[] Canonical(FontResolver fonts, ShapedVerticalText stack) =>
        IrJson.WriteUtf8(Document(fonts, stack));

    /// <summary>
    /// Builds the carrier document around op lists rather than shaped lines — FS-06 §8's output,
    /// which is <c>text</c> ops and <c>fillRect</c> ops interleaved.
    /// </summary>
    /// <remarks>
    /// A second entry point rather than a widened first one: <see cref="Document(FontResolver, ShapedLine[])"/>
    /// takes
    /// <see cref="ShapedLine"/> because §6's own output is text ops alone, and a caller that handed
    /// it a decorated list would have flattened the very interleaving §8's paint order is about.
    /// Everything outside <c>pages[0].ops</c> is the same carrier, for the same reasons.
    /// </remarks>
    /// <param name="fonts">The resolver whose faces the ops index.</param>
    /// <param name="segments">The decorated segments, whose ops go on the one page in order.</param>
    /// <returns>The document.</returns>
    internal static DocumentIr DocumentOfOps(FontResolver fonts, params IReadOnlyList<IrOp>[] segments)
    {
        List<IrOp> ops = [];
        foreach (IReadOnlyList<IrOp> segment in segments)
        {
            ops.AddRange(segment);
        }

        return new DocumentIr(
            IrJson.IrVersion,
            new IrMeta(CarrierEngineVersion, EmptySha256, Deterministic: true, Title: null),
            fonts.ToIrFonts(),
            [],
            [new IrPage(IrValidator.MinPageSidePt, IrValidator.MinPageSidePt, ops)]);
    }

    /// <summary>Serializes the op-list carrier document to canonical IR bytes (FS-08 §6).</summary>
    /// <param name="fonts">The resolver whose faces the ops index.</param>
    /// <param name="segments">The decorated segments.</param>
    /// <returns>The canonical bytes — UTF-8, no BOM, LF endings, one trailing LF.</returns>
    internal static byte[] CanonicalOps(FontResolver fonts, params IReadOnlyList<IrOp>[] segments) =>
        IrJson.WriteUtf8(DocumentOfOps(fonts, segments));
}
