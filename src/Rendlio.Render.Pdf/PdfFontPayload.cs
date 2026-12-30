using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// What <see cref="IPdfEmitter.EmbedFont"/> needs for one font beyond the <c>IrFont</c> record
/// itself, keyed outside the record by the <c>IrFont.Id</c> it belongs to (FS-06 §11.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this type exists at all.</b> Its nine members are <c>Rendlio.Text.FontSubset</c>'s nine
/// payload members, in order, and that class's own remarks call the seam settled. This is not a
/// second design of it: <c>Rendlio.Text</c> references <c>Rendlio.Ooxml</c> and <c>Rendlio.Model</c>,
/// so <c>Rendlio.Render.Pdf</c> naming <c>FontSubset</c> would put stages 1 and 2 in an emitter's
/// reference closure and break FS-00 §3 R1 — the rule that the IR is the only interface the
/// emitters see. <c>Rendlio.Engine</c> is the one project that references everything, so the copy
/// is made there, once, and the mapping is mechanical.
/// </para>
/// <para>
/// The alternative was moving <c>FontSubset</c> down to a leaf. It is FS-06's output and FS-06 owns
/// its shape (FS-00 §14 makes <c>Rendlio.Text</c>'s policy a family-shared contract), so that is an
/// FS-06 question and not something this front settles on the way past.
/// </para>
/// <para>
/// <b>Determinism.</b> Every member is already ordered where FS-06 produced it — the gids ascend and
/// <see cref="GidToUnicode"/> and <see cref="GidToAdvance"/> both enumerate ascending by gid — so an
/// emitter writing a <c>ToUnicode</c> CMap, a <c>CIDSet</c> or a <c>/W</c> array straight out of
/// them produces the same bytes on every host without sorting first (FS-00 §3 R4). Copying into this
/// record must preserve that order; it does not restore it.
/// </para>
/// </remarks>
/// <param name="SubsetBytes">The subset font file (FS-06 §11.2–§11.4).</param>
/// <param name="SubsetTag">The six-letter subset tag, used as <c>TAG+Family</c> (FS-06 §11.5).</param>
/// <param name="UsedGids">The retained gids, ascending.</param>
/// <param name="GidToUnicode">Gid to cluster string, enumerating ascending by gid.</param>
/// <param name="GidToAdvance">
/// The face's own advance per retained gid in font design units, enumerating ascending by gid and
/// total over <paramref name="UsedGids"/> — FS-07 §4's <c>/W</c> array and <c>TJ</c> rule are
/// written from it and from <paramref name="UnitsPerEm"/>.
/// </param>
/// <param name="UnitsPerEm">The face's <c>head.unitsPerEm</c>; never zero.</param>
/// <param name="GlyphCount">
/// <c>maxp.numGlyphs</c> of the subset program — one past the highest glyph id it defines, which
/// FS-06 §11.3's id-preserving subset keeps at the source face's own count. FS-07 §7 row 6's
/// <c>CIDSet</c> is written from it (ISO 19005-2 §6.2.11.4.2), and it is handed over for the reason
/// <paramref name="UnitsPerEm"/> is: it lives in <paramref name="SubsetBytes"/>' <c>maxp</c> and
/// reading it there would be a second sfnt reader.
/// </param>
/// <param name="Synthetic">
/// What FS-06 §14 leaves this back-end to synthesise for the font (FS-06 §11.6). Per font rather
/// than per run: FS-08 §3 gives each requested <c>(family, bold, italic)</c> its own <c>fonts[]</c>
/// row, so every run of one id is synthesised identically.
/// </param>
/// <param name="Descriptor">What the font descriptor states about the program (FS-07 §4).</param>
public sealed record PdfFontPayload(
    ReadOnlyMemory<byte> SubsetBytes,
    string SubsetTag,
    IReadOnlyList<ushort> UsedGids,
    IReadOnlyDictionary<ushort, string> GidToUnicode,
    IReadOnlyDictionary<ushort, ushort> GidToAdvance,
    ushort UnitsPerEm,
    ushort GlyphCount,
    SyntheticStyle Synthetic,
    FontDescriptorFacts Descriptor);
