namespace Rendlio.Text;

/// <summary>
/// What FS-06 hands FS-07 for one font (FS-06 §11.6): the subset bytes, the §11.5 subset tag, the
/// used-gid set and the <c>gid → unicode string</c> map — keyed by the <c>IrFontId</c> the four
/// belong to.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the FS-06↔FS-07 seam, and it is settled.</b> The consumer is
/// <c>IPdfEmitter.EmbedFont(int fontId, ReadOnlyMemory&lt;byte&gt; subsetBytes, string subsetTag,
/// IReadOnlyList&lt;ushort&gt; usedGids, IReadOnlyDictionary&lt;ushort, string&gt; gidToUnicode)</c>
/// (FS-07 §1), called once per <c>DocumentIr.fonts[]</c> entry in array order and before any page.
/// Every member below is one of its arguments, in that order — so playing the seam is
/// <c>emitter.EmbedFont(subset.IrFontId, subset.SubsetBytes, subset.SubsetTag, subset.UsedGids,
/// subset.GidToUnicode)</c> and there is nothing left for the consuming front to derive.
/// </para>
/// <para>
/// <b>Why the tag rides along.</b> FS-06 §11.6 lists it because FS-07 consumes it and never derives
/// it: a handoff carrying the bytes without the tag would leave §11.5's formula to be implemented
/// twice, once on each side of a seam neither front owns end to end, and a tag derived two ways is
/// two tags. That outcome is priced in FS-07 §2's ADR-001 swap-criteria table, row 3 — "inability
/// to honour the FS-06 §11 subset/tag contract byte-exactly" — which is a criterion that triggers
/// building an in-house emitter at M4.
/// </para>
/// <para>
/// <b>What FS-07 does with each.</b> The bytes become the embedded font file stream (FS-07 §4); the
/// tag becomes the <c>TAG+Family</c> prefix of <c>BaseFont</c>, composed there from this tag and
/// <c>IrFont.Family</c> so that exactly one place spells it; <see cref="UsedGids"/> feeds the
/// <c>/W</c> array and the PDF/A-2b <c>CIDSet</c>; <see cref="GidToUnicode"/> feeds the
/// <c>ToUnicode</c> CMap (FS-07 §7). None of that happens here — FS-06 emits no PDF objects.
/// </para>
/// <para>
/// <b>Determinism.</b> Every member is ordered: the gids ascend, and
/// <see cref="GidToUnicode"/> enumerates ascending by gid, so a consumer writing a <c>ToUnicode</c>
/// CMap or a <c>CIDSet</c> from them produces the same bytes on every run and on every host
/// without having to sort first (FS-00 §3 R4).
/// </para>
/// </remarks>
public sealed class FontSubset
{
    internal FontSubset(
        int irFontId,
        ReadOnlyMemory<byte> subsetBytes,
        string subsetTag,
        IReadOnlyList<ushort> usedGids,
        IReadOnlyDictionary<ushort, string> gidToUnicode)
    {
        IrFontId = irFontId;
        SubsetBytes = subsetBytes;
        SubsetTag = subsetTag;
        UsedGids = usedGids;
        GidToUnicode = gidToUnicode;
    }

    /// <summary>
    /// Which face this is: the <c>IrFontId</c> FS-06 §1 assigned, which is IR <c>fonts[].id</c>
    /// (FS-08 §3) and <c>EmbedFont</c>'s <c>fontId</c>.
    /// </summary>
    /// <remarks>
    /// FS-06 §11.6's handoff is "per font", and this is what that means. It is the key rather than
    /// a fifth payload member: the four members after it are the ones the clause enumerates.
    /// </remarks>
    public int IrFontId { get; }

    /// <summary>
    /// The subset font file (FS-06 §11.2–§11.4): the retained tables, original glyph ids intact,
    /// with valid table checksums and <c>head.checkSumAdjustment</c>.
    /// </summary>
    /// <remarks>
    /// Byte-identical for the same face and the same used gids on every run and on every host — the
    /// front's standing determinism metric, measured by <c>spec/fixtures/TXT/subset-determinism</c>
    /// as a double-emission byte-compare and as a win-x64 ↔ linux-x64 cross-compare (FS-07 §8).
    /// </remarks>
    public ReadOnlyMemory<byte> SubsetBytes { get; }

    /// <summary>
    /// FS-06 §11.5's six-letter subset tag:
    /// <c>tag = concat over i in 0..5 of char('A' + SHA256(sourceSha256Bytes ∥
    /// sortedGidListBigEndian)[i] mod 26)</c>, used as <c>TAG+Family</c> (e.g.
    /// <c>BCDEFG+Carlito</c>).
    /// </summary>
    /// <remarks>
    /// Content-derived, never random (RENDLIO002). Both operands are pinned by §11.5 itself, so the
    /// formula has one answer on every machine: <c>sourceSha256Bytes</c> is the 32 raw digest bytes
    /// of <c>ResolvedFont.SourceSha256</c> — not the UTF-8 of its hex text — and
    /// <c>sortedGidListBigEndian</c> is the retained gid set of <see cref="UsedGids"/>, ascending,
    /// each gid two bytes big-endian.
    /// </remarks>
    public string SubsetTag { get; }

    /// <summary>
    /// FS-06 §11.5's retained gid set: the gids the document's shaped runs used, plus the gid 0
    /// §11.1 always retains, ascending and without repeats.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the very list <see cref="SubsetTag"/> hashes — one list, so the number FS-07 receives
    /// and the number the tag was derived from cannot drift apart.
    /// </para>
    /// <para>
    /// Composite components are <b>not</b> here. A subset keeps the outlines a retained composite
    /// glyph is built from, because emptying them would keep the glyph's id and draw nothing; but
    /// §11.5 defines the retained gid set as "the used gids plus the always-retained gid 0", and a
    /// component is not a glyph the document draws on its own. So this list — and therefore the tag
    /// — depends on the text and the font identity, not on how a face happens to build its outlines.
    /// </para>
    /// </remarks>
    public IReadOnlyList<ushort> UsedGids { get; }

    /// <summary>
    /// FS-06 §11.6's <c>gid → unicode string</c> map, built from the §6.6 cluster maps: a cluster of
    /// several characters maps its whole string to its <b>lead</b> glyph, which is ligature-safe
    /// because a ligature is exactly the case where several characters became one glyph.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Enumerates ascending by gid. A gid no cluster led — the non-lead glyph of a cluster that
    /// produced several, and every composite component — has no entry: §11.6 states the rule for a
    /// cluster's lead glyph and inventing a string for the rest would put text in a
    /// <c>ToUnicode</c> CMap that no cluster said.
    /// </para>
    /// <para>
    /// Where two clusters of one document reach one gid with different strings, the shortest string
    /// wins and an ordinal comparison breaks the tie — FS-06 OPEN-14, whose row explains why that
    /// rule and not first-seen. It is chosen for determinism and for nothing else: on Carlito's
    /// <c>fi</c> ligature it keeps U+FB01 over <c>f</c>+<c>i</c>, so a consumer of this map can
    /// extract a presentation form for text that was typed as two letters. The row carries the
    /// counterexample and the discovery task.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<ushort, string> GidToUnicode { get; }
}
