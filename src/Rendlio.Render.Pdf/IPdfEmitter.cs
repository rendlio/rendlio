using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// The conformance profile one emission targets (FS-07 §7), selected by the CLI
/// <c>--format</c> flag (FS-10 §2): <c>pdf</c> — the default — gives <see cref="Pdf17"/> and
/// <c>pdfa</c> gives <see cref="PdfA2b"/>. <c>png</c> selects the FS-07 §10 rasteriser instead
/// and reaches no profile at all.
/// </summary>
public enum PdfProfile
{
    /// <summary>PDF 1.7 — the default.</summary>
    Pdf17,

    /// <summary>
    /// PDF/A-2b, ISO 19005-2 level B: the whole FS-07 §7 checklist applies, and the acceptance
    /// bar is zero failed veraPDF rules.
    /// </summary>
    PdfA2b,
}

/// <summary>
/// The document-level metadata of one emission (FS-07 §1, §8, §9).
/// </summary>
/// <remarks>
/// <para>
/// None of it comes from the IR, and that is deliberate. <see cref="Producer"/> and
/// <see cref="Creator"/> are FS-07 §9 constants; the two dates and <see cref="DocumentId"/> are
/// FS-07 §8's determinism rules, whose inputs — the input bytes and the canonicalized options
/// JSON — are stage-1 and stage-0 facts the display list does not carry. The emitter is handed
/// the finished values and computes none of them.
/// </para>
/// <para>
/// <see cref="Title"/> is the resolved title, not the IR's. <c>IrMeta.Title</c> is
/// <see langword="null"/> when the title is "the filename stem" (FS-08 §3); this one is
/// <see langword="null"/> only when FS-07 §9 says to omit Title altogether, which is its third
/// rule and its third rule only — a stdin input whose IR carries no Title. A piped run that
/// <em>was</em> given one emits it exactly as a file-based run does: FS-10 §2's <c>--title</c>
/// row states the same condition from the CLI's side ("omitted when the input is stdin and no
/// <c>--title</c> is given"), and FS-07 OPEN-4 owns only what a stdin run that asked for nothing
/// should get. The two nulls mean different things, so the resolution happens above the emitter
/// and the result arrives here.
/// </para>
/// </remarks>
/// <param name="Title">Document title, or <see langword="null"/> to omit it entirely (FS-07 §9).</param>
/// <param name="Producer">The <c>Producer</c> string, <c>Rendlio Sheets &lt;semver&gt;</c> (FS-07 §9).</param>
/// <param name="Creator">The <c>Creator</c> string, <c>Rendlio Sheets</c> (FS-07 §9).</param>
/// <param name="CreationDate">DocInfo/XMP creation date; pinned to 2000-01-01T00:00:00Z in deterministic mode (FS-07 §8 item 1).</param>
/// <param name="ModDate">DocInfo/XMP modification date; equal to <paramref name="CreationDate"/> in deterministic mode.</param>
/// <param name="DocumentId">
/// Exactly <see cref="DocumentIdLength"/> bytes: both entries of the PDF <c>/ID</c> array and the
/// source of the XMP <c>xmpMM:DocumentID</c> UUID (FS-07 §8 item 2).
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="DocumentId"/> is <see langword="null"/>.</exception>
/// <exception cref="ArgumentException"><paramref name="DocumentId"/> is not <see cref="DocumentIdLength"/> bytes long.</exception>
public sealed record PdfDocMeta(
    string? Title,
    string Producer,
    string Creator,
    DateTimeOffset CreationDate,
    DateTimeOffset ModDate,
    byte[] DocumentId)
{
    /// <summary>
    /// The exact length of <see cref="DocumentId"/> in bytes. FS-07 §8 item 2 derives it as the
    /// first 16 bytes of a SHA-256, and a PDF <c>/ID</c> entry is conventionally that long.
    /// </summary>
    public const int DocumentIdLength = 16;

    /// <summary>
    /// The document identifier, exactly <see cref="DocumentIdLength"/> bytes.
    /// </summary>
    /// <remarks>
    /// The length is a stated invariant the type system cannot carry, and every consumer reads a
    /// fixed number of bytes out of it — both entries of the <c>/ID</c> array, and the XMP UUID
    /// with its RFC 4122 version and variant bits forced — so a short array would surface as a
    /// truncated identifier or an index out of range deep inside an emitter rather than at the
    /// call that built the wrong value. Checked on construction and on the <c>init</c> accessor,
    /// because a <c>with</c> expression assigns the member directly and would otherwise walk past
    /// a check written only in the constructor.
    /// </remarks>
    public byte[] DocumentId
    {
        get => _documentId;

        init => _documentId = value is null
            ? throw new ArgumentNullException(nameof(DocumentId))
            : value.Length == DocumentIdLength
                ? value
                : throw new ArgumentException(WrongLength(value.Length), nameof(DocumentId));
    }

    private readonly byte[] _documentId = DocumentId is null
        ? throw new ArgumentNullException(nameof(DocumentId))
        : DocumentId.Length == DocumentIdLength
            ? DocumentId
            : throw new ArgumentException(WrongLength(DocumentId.Length), nameof(DocumentId));

    /// <summary>Why a document id of the wrong size is refused.</summary>
    /// <param name="actual">The length that arrived.</param>
    /// <returns>The message.</returns>
    private static string WrongLength(int actual) =>
        $"FS-07 §8 item 2 makes the document id exactly {DocumentIdLength} bytes — the first "
        + $"{DocumentIdLength} of a SHA-256, written to both entries of the PDF /ID array — and "
        + $"this one is {actual}.";
}

/// <summary>
/// The seam between the engine and any PDF writer (FS-07 §1). The layout/render pipeline never
/// touches a PDF API directly: it plays one <see cref="DocumentIr"/> into this interface exactly
/// once, in order, and <see cref="IrPlayback"/> is the code that does it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything this interface names comes from <c>Rendlio.Ir</c> or the BCL.</b> FS-07 §1 spells
/// the geometry, colour and text arguments as <c>RectPt</c>, <c>PathPt</c>, <c>Rgba</c>,
/// <c>FillRule</c>, <c>TextRunIr</c> and <c>ImagePayload</c>; those are the FS-08 types under their
/// FS-07 names, and they are bound to the FS-08 declarations rather than restated here:
/// </para>
/// <list type="table">
///   <listheader><term>FS-07 §1</term><description>FS-08 §3 / §3.1</description></listheader>
///   <item><term><c>RectPt</c></term><description><see cref="IrRect"/></description></item>
///   <item><term><c>PathPt</c></term><description><c>IReadOnlyList&lt;IrPathSeg&gt;</c></description></item>
///   <item><term><c>Rgba</c></term><description><see langword="uint"/> 0xRRGGBBAA (FS-08 §4)</description></item>
///   <item><term><c>FillRule</c></term><description><see cref="IrFillRule"/></description></item>
///   <item><term><c>TextRunIr</c></term><description><see cref="IrTextOp"/></description></item>
///   <item><term><c>ImagePayload</c></term><description><see cref="IrImage"/></description></item>
/// </list>
/// <para>
/// The alternative — FS-07-local shapes plus a conversion — was rejected. A conversion is a place
/// where the two representations can disagree, and FS-08 §2 rule 1 says that a decision an emitter
/// has to make means the IR is under-specified; FS-07 §10 rasterises PNG from the same document, so
/// a second shape would need a second conversion and §11's pixel agreement would then rest on two
/// translations staying identical. Binding to FS-08 also satisfies the bar this contract exists to
/// meet: a second implementation of this interface is writable against nothing above stage 6
/// (FS-00 §3 R1), because <c>Rendlio.Ir</c> is a leaf library (FS-00 §4).
/// </para>
/// <para>
/// <b>Where this differs from FS-07 §1's original block</b>, all five recorded in §1 itself:
/// image ids are <see langword="int"/> rather than <c>string</c> (FS-08 §3 makes them dense 0-based
/// indices, and §1 already typed the font id that way); <c>RegisterImage</c> takes one
/// <see cref="IrImage"/> instead of an id plus a payload, because unlike §1's <c>ImagePayload</c>
/// the IR record carries its own id; <c>dash</c> is nullable, because FS-08 §3.1 spells solid as an
/// absent dash and FS-08 §7 makes an empty one a validation error, so the two states have to stay
/// distinguishable at the seam; and <c>StrokePath</c> carries <c>cap</c> and <c>join</c>, which
/// FS-08 §3.1 puts on the op and §1's block omitted. What an emitter *writes* for them is now
/// settled: FS-07 OPEN-5 resolved to honouring all three caps and all three joins, so §4's stroke
/// row writes the op's own values as its <c>J</c> and <c>j</c> operands and §11's raster paint
/// takes the matching <c>SKStrokeCap</c>/<c>SKStrokeJoin</c>. Carrying the values here is what
/// left that answer reachable, and it is what an implementation of this interface needs to write
/// it. And <c>EmbedFont</c> takes the <see cref="IrFont"/> record rather than its id, for the
/// reason <c>RegisterImage</c> takes the <see cref="IrImage"/>: the record carries its own id, and
/// it carries the <c>Family</c> that FS-06 §11.5's <c>TAG+Family</c> name needs beside the tag the
/// handoff supplies — an emitter handed the id alone would have to be given the font table a
/// second way to spell <c>/BaseFont</c> (RE-688).
/// </para>
/// <para>
/// <b>Font bytes arrive as parameters, not through a project reference.</b> The seven
/// <see cref="EmbedFont"/> arguments after the <see cref="IrFont"/> are
/// <c>Rendlio.Text.FontSubset</c>'s seven payload members in order (FS-06 §11.6), keyed by the
/// record's <c>Id</c>; but <c>Rendlio.Text</c> references <c>Rendlio.Ooxml</c> and
/// <c>Rendlio.Model</c>, so an emitter that named the type would reach stages 1 and 2 and break
/// FS-00 §3 R1. The engine — the one project that references everything — does the mapping.
/// </para>
/// <para>
/// <b>The last two are why the parameter list grew, and they are not derivable here.</b> FS-07 §4's
/// <c>/W</c> array and its <c>TJ</c> adjustments both need the <em>font's</em> advance per gid.
/// It is inside <c>subsetBytes</c>, and the only way to reach it from this assembly is a second
/// sfnt reader — two implementations of one format, free to disagree about a face both fronts must
/// agree on. FS-06 §11.6 hands it over instead, for the same reason it hands over the subset tag
/// (RE-765, closing FS-07 OPEN-6).
/// </para>
/// <para>
/// <b>Lifetime.</b> An emitter holds the document under construction, so it is
/// <see cref="IDisposable"/> and the caller owns it. <see cref="IrPlayback.Play"/> never disposes
/// one.
/// </para>
/// </remarks>
public interface IPdfEmitter : IDisposable
{
    /// <summary>Opens the document. Called once, before everything else.</summary>
    /// <param name="meta">DocInfo/XMP metadata (FS-07 §9).</param>
    /// <param name="profile">The conformance profile to write (FS-07 §7).</param>
    /// <param name="deterministic">
    /// True when FS-07 §8's deterministic rules apply. <see cref="IrPlayback.Play"/> passes
    /// <c>IrMeta.Deterministic</c>, so the bit has one source.
    /// </param>
    public void BeginDoc(PdfDocMeta meta, PdfProfile profile, bool deterministic);

    /// <summary>
    /// Embeds one font. Called once per <c>DocumentIr.Fonts</c> entry, in array order, before any
    /// page (FS-07 §1). The arguments are FS-06 §11.6's per-font handoff, in its order.
    /// </summary>
    /// <param name="font">
    /// The <c>DocumentIr.Fonts</c> entry this subset belongs to. <c>IrTextOp.FontId</c> resolves to
    /// its <c>Id</c>; its <c>Family</c> is the second half of the <c>TAG+Family</c> name FS-06 §11.5
    /// gives the embedded font, composed by the emitter in exactly one place from this record and
    /// <paramref name="subsetTag"/>; its <c>Italic</c> is what the font descriptor's <c>Flags</c>
    /// reads (FS-07 §4).
    /// </param>
    /// <param name="subsetBytes">The subset font file (FS-06 §11.2–§11.4).</param>
    /// <param name="subsetTag">The six-letter subset tag, used as <c>TAG+Family</c> (FS-06 §11.5).</param>
    /// <param name="usedGids">The retained gids, ascending; feeds the PDF/A-2b <c>CIDSet</c>.</param>
    /// <param name="gidToUnicode">Gid to cluster string, ascending by gid; feeds the <c>ToUnicode</c> CMap (FS-07 §4).</param>
    /// <param name="gidToAdvance">
    /// The face's own advance per retained gid in font design units, ascending by gid and total over
    /// <paramref name="usedGids"/>. With <paramref name="unitsPerEm"/> it is what §4's <c>/W</c>
    /// array and its <c>TJ</c> rule are written from; the emitter does not read it out of
    /// <paramref name="subsetBytes"/>, which would be a second sfnt reader (FS-06 §11.6).
    /// </param>
    /// <param name="unitsPerEm">
    /// The face's <c>head.unitsPerEm</c>: the em <paramref name="gidToAdvance"/> is measured in, so
    /// a <c>/W</c> entry is <c>advance × 1000 / unitsPerEm</c> (FS-07 §4). Never zero.
    /// </param>
    /// <param name="glyphCount">
    /// The subset program's <c>maxp.numGlyphs</c>: one past the highest glyph id it defines. FS-07
    /// §7 row 6's <c>CIDSet</c> is written from it, because ISO 19005-2 §6.2.11.4.2 makes that set
    /// "all CIDs which are present in the font program, regardless of whether a CID in the font is
    /// referenced or used by the PDF or not" — and FS-06 §11.3's subset keeps the face's original
    /// ids, so every dropped gid is still a defined slot with an empty <c>glyf</c> record. Like
    /// <paramref name="unitsPerEm"/> it is inside <paramref name="subsetBytes"/> and is handed over
    /// rather than read there (FS-06 §11.6). Never zero.
    /// </param>
    /// <param name="synthetic">
    /// What FS-06 §14 leaves this back-end to synthesise, because FS-06 §1's style matching could
    /// not give the request the face it asked for: <see cref="SyntheticStyle.Bold"/> makes §4's
    /// text row draw in render mode 2 at <c>SyntheticStyleGeometry.BoldStrokeEmFraction</c> of the
    /// em, <see cref="SyntheticStyle.Oblique"/> puts
    /// <c>SyntheticStyleGeometry.ObliqueShear</c> into every <c>Tm</c> this font's runs write.
    /// Handed over rather than derived for the reason <paramref name="gidToAdvance"/> is: the
    /// subset describes the face that <em>was</em> used and so does
    /// <paramref name="font"/> (FS-08 §3), so nothing on this side of the seam records what was
    /// asked for.
    /// </param>
    /// <param name="descriptor">
    /// What the font descriptor states about the program (ISO 32000-1 table 122), in design units over
    /// <paramref name="unitsPerEm"/>, and which kind of outlines the program has, which decides between
    /// a CIDFontType2 and a CIDFontType0 (FS-07 §4). Inside <paramref name="subsetBytes"/> or measured
    /// on the face, and handed over for the reason <paramref name="gidToAdvance"/> is.
    /// </param>
    public void EmbedFont(IrFont font, ReadOnlyMemory<byte> subsetBytes, string subsetTag,
                   IReadOnlyList<ushort> usedGids, IReadOnlyDictionary<ushort, string> gidToUnicode,
                   IReadOnlyDictionary<ushort, ushort> gidToAdvance, ushort unitsPerEm,
                   ushort glyphCount, SyntheticStyle synthetic, FontDescriptorFacts descriptor);

    /// <summary>
    /// Registers one image. Called once per <c>DocumentIr.Images</c> entry, in array order, after
    /// the fonts and before any page (FS-07 §1).
    /// </summary>
    /// <param name="payload">
    /// The IR image: its id, codec and encoded bytes (FS-08 §3). Pixel dimensions and the presence
    /// of an alpha channel are inside those bytes, and reading them is the emitter's job — FS-07 §6
    /// decides per codec whether the bytes pass through or are transcoded.
    /// </param>
    public void RegisterImage(IrImage payload);

    /// <summary>Opens a page. Every op that follows belongs to it, until <see cref="EndPage"/>.</summary>
    /// <param name="widthPt">Page width, pt.</param>
    /// <param name="heightPt">Page height, pt.</param>
    public void BeginPage(double widthPt, double heightPt);

    /// <summary>Pushes graphics state — the clip, since the IR has no transforms (FS-08 §3.1).</summary>
    public void Save();

    /// <summary>Pops graphics state. Balances a <see cref="Save"/> within the page.</summary>
    public void Restore();

    /// <summary>Intersects the current clip with a rectangle.</summary>
    /// <param name="rect">The clip rectangle, pt.</param>
    public void ClipRect(IrRect rect);

    /// <summary>Fills an axis-aligned rectangle.</summary>
    /// <param name="rect">The rectangle, pt.</param>
    /// <param name="rgba">Fill colour, 0xRRGGBBAA (FS-08 §4).</param>
    /// <param name="tile">The picture to fill it with, whose dots have that colour, or <see langword="null"/> for the colour alone.</param>
    public void FillRect(IrRect rect, uint rgba, IrTile? tile = null);

    /// <summary>Fills a path.</summary>
    /// <param name="path">Path segments in the FS-08 §3.1 SVG subset — only M, L, C and Z.</param>
    /// <param name="rgba">Fill colour, 0xRRGGBBAA.</param>
    /// <param name="fillRule">Winding rule.</param>
    /// <param name="tile">The picture to fill it with, whose dots have that colour, or <see langword="null"/> for the colour alone.</param>
    public void FillPath(IReadOnlyList<IrPathSeg> path, uint rgba, IrFillRule fillRule, IrTile? tile = null);

    /// <summary>Strokes a path.</summary>
    /// <param name="path">Path segments in the FS-08 §3.1 SVG subset.</param>
    /// <param name="rgba">Stroke colour, 0xRRGGBBAA.</param>
    /// <param name="widthPt">Stroke width, pt.</param>
    /// <param name="dash">On/off dash lengths in pt, or <see langword="null"/> for a solid stroke.</param>
    /// <param name="cap">
    /// End-cap style carried by the op (FS-08 §3.1). Drawn as asked: FS-07 §4 writes it as the
    /// <c>J</c> operand, whose values are butt, round and square in that order.
    /// </param>
    /// <param name="join">
    /// Join style carried by the op (FS-08 §3.1). Drawn as asked: FS-07 §4 writes it as the
    /// <c>j</c> operand, whose values are miter, round and bevel in that order.
    /// </param>
    public void StrokePath(IReadOnlyList<IrPathSeg> path, uint rgba, double widthPt,
                    IReadOnlyList<double>? dash, IrLineCap cap, IrLineJoin join);

    /// <summary>Strokes a single segment: borders and gridlines.</summary>
    /// <param name="x1">Start x, pt.</param>
    /// <param name="y1">Start y, pt.</param>
    /// <param name="x2">End x, pt.</param>
    /// <param name="y2">End y, pt.</param>
    /// <param name="rgba">Stroke colour, 0xRRGGBBAA.</param>
    /// <param name="widthPt">Stroke width, pt.</param>
    /// <param name="dash">On/off dash lengths in pt, or <see langword="null"/> for a solid stroke.</param>
    /// <remarks>
    /// No cap and no join, because FS-08 §3.1 puts neither on this op. FS-07 §4's Line row
    /// therefore writes <c>Rendlio.Ir.EmitterStrokeState.LineOpCap</c> and
    /// <c>LineOpJoin</c> — §3.1's <c>strokePath</c> defaults — rather than leaving whatever the
    /// previous op set standing.
    /// </remarks>
    public void Line(double x1, double y1, double x2, double y2, uint rgba, double widthPt,
              IReadOnlyList<double>? dash);

    /// <summary>Draws one shaped run.</summary>
    /// <param name="run">
    /// The IR text op itself: font, size, colour, pen origin, direction, the logical-order string
    /// and the visual-order glyphs. Glyph positions are FS-07 §4's shared
    /// <c>GlyphPlacement.Resolve</c>, so the PDF and PNG paths place identically.
    /// </param>
    public void TextRun(IrTextOp run);

    /// <summary>Draws a registered image into a rectangle.</summary>
    /// <param name="imageId">The <c>IrImage.Id</c> passed to <see cref="RegisterImage"/>.</param>
    /// <param name="rect">Destination rectangle, pt; aspect was handled upstream.</param>
    public void Image(int imageId, IrRect rect);

    /// <summary>Makes an area of the current page clickable. Called after the page's ops; it paints nothing.</summary>
    /// <param name="link">
    /// The IR link (FS-08 §3.3). Its target may be a page that has not been opened yet.
    /// </param>
    public void Link(IrLink link);

    /// <summary>Closes the current page.</summary>
    public void EndPage();

    /// <summary>Closes the document and returns its bytes.</summary>
    /// <returns>The finished PDF.</returns>
    public byte[] EndDoc();
}
