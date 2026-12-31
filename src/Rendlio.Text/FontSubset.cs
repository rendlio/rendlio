using Rendlio.Ir;

namespace Rendlio.Text;

/// <summary>
/// What FS-06 hands FS-07 for one font (FS-06 §11.6): the subset bytes, the §11.5 subset tag, the
/// used-gid set, the <c>gid → unicode string</c> map and the <c>gid → advance</c> map with the
/// face's <c>unitsPerEm</c>, and the subset program's <c>maxp.numGlyphs</c> — keyed by the
/// <c>IrFontId</c> they belong to.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the FS-06↔FS-07 seam, and it is settled.</b> The consumer is
/// <c>IPdfEmitter.EmbedFont(IrFont font, ReadOnlyMemory&lt;byte&gt; subsetBytes, string subsetTag,
/// IReadOnlyList&lt;ushort&gt; usedGids, IReadOnlyDictionary&lt;ushort, string&gt; gidToUnicode,
/// IReadOnlyDictionary&lt;ushort, ushort&gt; gidToAdvance, ushort unitsPerEm, ushort glyphCount)</c>
/// (FS-07 §1), called once per <c>DocumentIr.fonts[]</c> entry in array order and before any page.
/// The first argument is that <c>fonts[]</c> record — <see cref="IrFontId"/> indexes it — and every
/// member below it is one of the remaining arguments, in that order, so playing the seam is
/// <c>emitter.EmbedFont(fonts[subset.IrFontId], subset.SubsetBytes, subset.SubsetTag,
/// subset.UsedGids, subset.GidToUnicode, subset.GidToAdvance, subset.UnitsPerEm,
/// subset.GlyphCount)</c> and there is
/// nothing left for the consuming front to derive.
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
/// <b>Why the advances ride along.</b> The tag's argument again, and RE-765's answer. FS-07 §4's
/// <c>TJ</c> adjustments encode <c>(nominalAdvance − adv_k) × 1000 / size</c> and its CIDFont
/// <c>/W</c> array records the face's own advance per gid; <c>adv_k</c> is the IR's shaped advance
/// (FS-08 §3.1), so <c>nominalAdvance</c> can only be the <em>font's</em>, and read as
/// <c>adv_k</c> every adjustment is zero and the rule is vacuous. The number is inside
/// <see cref="SubsetBytes"/> — FS-06 §11.2 retains <c>head</c>, <c>hhea</c> and <c>hmtx</c> — and
/// FS-07 cannot reach it: FS-07 §1 keeps <c>Rendlio.Render.Pdf</c> on <c>Rendlio.Ir</c> and
/// <c>Rendlio.Report</c> alone, so an <c>InternalsVisibleTo</c> grant would not help (visibility is
/// not a reference) and parsing <c>hmtx</c> on the far side would put a second sfnt reader in the
/// tree. So the advance is handed over rather than derived twice.
/// </para>
/// <para>
/// <b>What FS-07 does with each.</b> The bytes become the embedded font file stream (FS-07 §4); the
/// tag becomes the <c>TAG+Family</c> prefix of <c>BaseFont</c>, composed there from this tag and
/// <c>IrFont.Family</c> so that exactly one place spells it; <see cref="UsedGids"/> feeds the
/// PDF/A-2b <c>CIDSet</c>'s obligation to cover every glyph the document draws;
/// <see cref="GlyphCount"/> is the set's extent (ISO 19005-2 §6.2.11.4.2);
/// <see cref="GidToUnicode"/> feeds the <c>ToUnicode</c> CMap (FS-07 §4);
/// <see cref="GidToAdvance"/> over <see cref="UnitsPerEm"/> feeds the <c>/W</c> array and the
/// <c>TJ</c> rule. None of that happens here — FS-06 emits no PDF objects.
/// </para>
/// <para>
/// <b>Determinism.</b> Every member is ordered: the gids ascend, and <see cref="GidToUnicode"/> and
/// <see cref="GidToAdvance"/> both enumerate ascending by gid, so a consumer writing a
/// <c>ToUnicode</c> CMap, a <c>CIDSet</c> or a <c>/W</c> array from them produces the same bytes on
/// every run and on every host without having to sort first (FS-00 §3 R4).
/// </para>
/// </remarks>
public sealed class FontSubset
{
    internal FontSubset(
        int irFontId,
        ReadOnlyMemory<byte> subsetBytes,
        string subsetTag,
        IReadOnlyList<ushort> usedGids,
        IReadOnlyDictionary<ushort, string> gidToUnicode,
        IReadOnlyDictionary<ushort, ushort> gidToAdvance,
        ushort unitsPerEm,
        ushort glyphCount,
        SyntheticStyle synthetic,
        FontDescriptorFacts descriptor)
    {
        IrFontId = irFontId;
        SubsetBytes = subsetBytes;
        SubsetTag = subsetTag;
        UsedGids = usedGids;
        GidToUnicode = gidToUnicode;
        GidToAdvance = gidToAdvance;
        UnitsPerEm = unitsPerEm;
        GlyphCount = glyphCount;
        Synthetic = synthetic;
        Descriptor = descriptor;
    }

    /// <summary>
    /// Which face this is: the <c>IrFontId</c> FS-06 §1 assigned, which is IR <c>fonts[].id</c>
    /// (FS-08 §3) and therefore the <c>Id</c> of the <c>IrFont</c> record <c>EmbedFont</c> takes as
    /// its first argument (FS-07 §1 consequence 5).
    /// </summary>
    /// <remarks>
    /// FS-06 §11.6's handoff is "per font", and this is what that means. It is the key rather than
    /// a payload member: the members after it are the ones the clause enumerates.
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
    /// §11.1 always retains, ascending and without repeats. It is also the domain of
    /// <see cref="GidToAdvance"/>.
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
    /// rule and not first-seen. It is chosen for determinism and for nothing else: on a ligature
    /// that typed letters reach — lam and alef, in Arabic — it keeps the presentation form, so a
    /// consumer of this map can extract that for text that was typed as two letters. The row carries
    /// the counterexample and the discovery task.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<ushort, string> GidToUnicode { get; }

    /// <summary>
    /// FS-06 §11.6's <c>gid → advance</c> map: the face's own horizontal advance for each retained
    /// gid, in font design units over <see cref="UnitsPerEm"/>, exactly as <c>hmtx</c> states it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Total over <see cref="UsedGids"/>, and enumerating ascending by gid.</b> Every retained
    /// gid has an entry and no other gid does — unlike <see cref="GidToUnicode"/>, which is partial
    /// because only a cluster's lead glyph has a string. <c>hmtx</c> defines an advance for every
    /// glyph a face declares, including the trailing-advance run past
    /// <c>hhea.numberOfHMetrics</c>, so totality costs nothing and it is what lets FS-07 write a
    /// <c>/W</c> entry for every drawn glyph instead of falling back on <c>/DW</c>.
    /// </para>
    /// <para>
    /// <b>Design units, not thousandths.</b> PDF wants <c>advance × 1000 / unitsPerEm</c> for
    /// <c>/W</c>, and that scaling is FS-07's to do: the design units are what the retained
    /// <c>hmtx</c> inside <see cref="SubsetBytes"/> holds, so the handoff and the embedded font
    /// program state one number rather than two — the agreement PDF requires of a <c>/W</c> array
    /// and the font it describes. Pre-scaling here would also round-trip an exact integer through
    /// binary floating point for the whole class of faces whose em is already 1000, where the
    /// design units <em>are</em> the <c>/W</c> values.
    /// </para>
    /// <para>
    /// Read out of the subset rather than out of the source face, so the property above holds by
    /// construction and not by comment. FS-06 §11.2 copies <c>hmtx</c> verbatim and §11.3 keeps
    /// original glyph ids, so the two are the same numbers either way.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<ushort, ushort> GidToAdvance { get; }

    /// <summary>
    /// <c>head.unitsPerEm</c> of the face: the em square <see cref="GidToAdvance"/>'s design units
    /// are measured in, and the denominator FS-07 §4 scales them by.
    /// </summary>
    /// <remarks>
    /// It travels with the advances because the advances mean nothing without it and FS-07 cannot
    /// read it: it is in <see cref="SubsetBytes"/>' <c>head</c> table, and reaching it there is the
    /// second sfnt reader FS-06 §11.6 declines to put in the tree. Never zero — a face declaring
    /// zero is refused at FS-06 §1 step 1, long before a subset is asked for.
    /// </remarks>
    public ushort UnitsPerEm { get; }

    /// <summary>
    /// <c>maxp.numGlyphs</c> of the <em>subset</em>: one past the highest glyph id the subset font
    /// program defines, which for FS-06 §11.3's id-preserving subset is the source face's own count.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>It rides along for the same reason the advances do, and the argument is ISO 19005-2's
    /// rather than this front's.</b> §6.2.11.4.2 makes a <c>CIDSet</c> identify "all CIDs which are
    /// present in the font program, regardless of whether a CID in the font is referenced or used by
    /// the PDF or not", and with FS-07 §4's <c>/CIDToGIDMap /Identity</c> the CIDs present are every
    /// glyph slot the program defines. §11.3 keeps the face's original ids and writes an empty
    /// <c>glyf</c> record for every gid it drops, so those slots are all still there: the subset of
    /// Carlito that <c>spec/fixtures/PDF/min-text</c> embeds retains 20 gids and defines 2 783
    /// (measured, RE-690). A <c>CIDSet</c> built from <see cref="UsedGids"/> therefore lists 20 of
    /// them and veraPDF fails the document — measured, on this repository's own emission, before
    /// this member existed.
    /// </para>
    /// <para>
    /// <b>FS-07 cannot read it.</b> It is <see cref="SubsetBytes"/>' <c>maxp</c>, and reaching it
    /// there is the second sfnt reader FS-06 §11.6 declines to put in the tree — the same argument
    /// that put <see cref="GidToAdvance"/> and <see cref="UnitsPerEm"/> here (RE-765, FS-07 OPEN-6)
    /// and that put <see cref="Descriptor"/> here after them. Never zero: a font with no glyphs is
    /// refused long before a subset is asked for.
    /// </para>
    /// </remarks>
    public ushort GlyphCount { get; }

    /// <summary>
    /// What the PDF back-end has to synthesise when it draws this font, because FS-06 §1's style
    /// matching could not give the request the face it asked for (FS-06 §14).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Not derivable on the far side, which is why it is on the handoff.</b> The subset is the
    /// face as it was resolved, so its <c>OS/2</c> and <c>head</c> describe the face that *was*
    /// used and say nothing about the one that was asked for; the request lives in
    /// <c>ResolvedFont.Requested</c>, a <c>Rendlio.Text</c> type FS-07 §1 may not name. And
    /// <c>IrFont</c> carries the used weight and slant for the same reason (FS-08 §3: "the resolved
    /// family actually used"), so an emitter comparing the record against the subset would find the
    /// two agreeing and conclude that nothing was synthesised. It travels beside the bytes exactly
    /// as the subset tag and the advances do, and for the same reason: FS-07 consumes it and never
    /// derives it.
    /// </para>
    /// <para>
    /// Per font rather than per run, and that is sound because FS-06 §1 assigns one
    /// <see cref="IrFontId"/> per <em>way a face is drawn</em>: the used family, weight, slant and
    /// digest, and these flags. A bold request over a Regular-only family therefore never shares an
    /// id with the regular request that reached the same face, so every run of one id is
    /// synthesised identically and no run is left unable to say what it needs.
    /// </para>
    /// </remarks>
    public SyntheticStyle Synthetic { get; }

    /// <summary>
    /// What the PDF's font descriptor states about the program: the box around its glyphs, its height
    /// and depth, its slant, its stems, and which kind of outlines it has — in design units over
    /// <see cref="UnitsPerEm"/>.
    /// </summary>
    /// <remarks>
    /// Six of them are required by ISO 32000-1 table 122 and every one is a font table away from
    /// <see cref="SubsetBytes"/>, which FS-07 §1 does not let that front read — the argument that put
    /// <see cref="GidToAdvance"/> here.
    /// </remarks>
    public FontDescriptorFacts Descriptor { get; }
}
