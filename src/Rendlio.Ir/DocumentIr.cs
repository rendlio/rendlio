namespace Rendlio.Ir;

/// <summary>
/// The Layout IR (FS-08): a flat, serializable display list that is the only interface the
/// PDF and PNG emitters see. It carries resolved geometry, resolved colors and resolved
/// glyphs — never cells, styles or font names (FS-08 §2 rule 1).
/// </summary>
/// <remarks>
/// <para>
/// Structural comparison of two documents is done by comparing their canonical JSON
/// (<see cref="IrJson.Write(DocumentIr)"/>), never by record equality: every collection
/// member below is compared by reference by the compiler-generated <c>Equals</c>.
/// </para>
/// <para>Frozen at <c>1.0</c> for M1 (FS-08 §2 rule 4); <c>1.1</c> adds <see cref="IrPage.Links"/>.</para>
/// </remarks>
/// <param name="IrVersion">IR semver: <c>"1.1"</c> if a page carries links, else <c>"1.0"</c>.</param>
/// <param name="Meta">Provenance and determinism metadata.</param>
/// <param name="Fonts">Font table; <see cref="IrTextOp.FontId"/> indexes it.</param>
/// <param name="Images">Image table; <see cref="IrImageOp.ImageId"/> indexes it.</param>
/// <param name="Pages">Pages in output order.</param>
public sealed record DocumentIr(
    string IrVersion,
    IrMeta Meta,
    IReadOnlyList<IrFont> Fonts,
    IReadOnlyList<IrImage> Images,
    IReadOnlyList<IrPage> Pages);

/// <summary>Document-level provenance (FS-08 §3).</summary>
/// <param name="EngineVersion">Engine version that produced the IR, e.g. <c>"0.3.1"</c>.</param>
/// <param name="SourceSha256">SHA-256 of the input workbook bytes, lowercase hex.</param>
/// <param name="Deterministic">True when the document was produced in deterministic mode.</param>
/// <param name="Title">Document title (FS-07 metadata); <see langword="null"/> means "use the filename stem".</param>
public sealed record IrMeta(
    string EngineVersion,
    string SourceSha256,
    bool Deterministic,
    string? Title);

/// <summary>A font actually used by at least one <see cref="IrTextOp"/> (FS-08 §3).</summary>
/// <param name="Id">Dense, 0-based id assigned in order of first use.</param>
/// <param name="Family">Resolved family actually used, e.g. <c>"Carlito"</c> — never the requested name.</param>
/// <param name="Weight">400 or 700 — the only weights Excel produces.</param>
/// <param name="Italic">True for the italic face.</param>
/// <param name="SourceSha256">
/// SHA-256 of the font file bytes fed to the subsetter, lowercase hex. For a font out of a collection
/// (<c>.ttc</c>) that is the one font as a file of its own, and not the collection (FS-06 §1).
/// </param>
public sealed record IrFont(
    int Id,
    string Family,
    int Weight,
    bool Italic,
    string SourceSha256);

/// <summary>An image actually drawn by at least one <see cref="IrImageOp"/> (FS-08 §3).</summary>
/// <param name="Id">Dense, 0-based id assigned in order of first use.</param>
/// <param name="Codec"><c>"jpeg"</c> or <c>"png"</c>; every other format is transcoded to png upstream (FS-01).</param>
/// <param name="Sha256">SHA-256 of <paramref name="Bytes"/>, lowercase hex.</param>
/// <param name="Bytes">The encoded image bytes; serialized as base64 (FS-08 §6).</param>
public sealed record IrImage(
    int Id,
    string Codec,
    string Sha256,
    byte[] Bytes);

/// <summary>One output page. Paint order is <see cref="Ops"/> order (FS-08 §3, §5).</summary>
/// <param name="WidthPt">Page width in points.</param>
/// <param name="HeightPt">Page height in points.</param>
/// <param name="Ops">Paint operations in paint order.</param>
/// <param name="Links">
/// The areas of the page that can be clicked, the topmost last; <see langword="null"/> for a page
/// without any (FS-08 §3.3).
/// </param>
public sealed record IrPage(
    double WidthPt,
    double HeightPt,
    IReadOnlyList<IrOp> Ops,
    IReadOnlyList<IrLink>? Links = null);
