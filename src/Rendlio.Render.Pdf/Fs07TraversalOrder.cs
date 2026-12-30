namespace Rendlio.Render.Pdf;

/// <summary>
/// One slot of FS-07 §8.3's fixed traversal order — the sequence object numbers are assigned in.
/// </summary>
/// <remarks>
/// The declaration order <b>is</b> the requirement, so the enum is read in order and the values are
/// never compared for anything but that. <see cref="Fs07TraversalOrder"/> is where the table lives.
/// </remarks>
internal enum Fs07ObjectSlot
{
    /// <summary>
    /// The document catalog. First, always — PdfSharp creates it on its first access, and
    /// <see cref="PdfSharpEmitter.BeginDoc"/> makes that access before any slot below holds an
    /// object.
    /// </summary>
    Catalog,

    /// <summary>
    /// The XMP metadata packet. <b>Not held at this position yet</b> — see
    /// <see cref="Fs07TraversalOrder"/>'s remarks for the measurement and its owner.
    /// </summary>
    XmpMetadata,

    /// <summary>
    /// The sRGB OutputIntent and the ICC profile stream it names (FS-07 §7 row 3), in that order.
    /// Written in both profiles, so this is the one slot that is never empty. <c>F-PDF-outputintent</c>.
    /// </summary>
    OutputIntent,

    /// <summary>
    /// The shared <c>ExtGState</c> objects, in FS-07 §5's ascending-alpha order — one per state of
    /// the document's <see cref="PdfExtGStateTable"/>, created by
    /// <see cref="PdfSharpEmitter.BeginDoc"/> and named from every page's
    /// <c>/Resources /ExtGState</c>. Empty for a document that paints nothing translucent.
    /// <c>F-PDF-alpha</c>'s document half.
    /// </summary>
    ExtGStates,

    /// <summary>
    /// The fonts, in <c>DocumentIr.Fonts</c> order, each one's descriptor, font file, CIDSet and
    /// ToUnicode adjacent. Slot: <c>F-PDF-embed-subset</c>.
    /// </summary>
    Fonts,

    /// <summary>
    /// The image XObjects, in <c>DocumentIr.Images</c> order, each one's <c>SMask</c> — when it has
    /// one — immediately after it. Created by <see cref="PdfSharpEmitter.RegisterImage"/>, which
    /// FS-07 §1 calls after every font and before any page; empty for a document that declares no
    /// image, and for a document whose every payload took FS-07 §6's fallback, which is written as
    /// no object rather than as a placeholder. Slot: <c>F-PDF-images</c>.
    /// </summary>
    Images,

    /// <summary>Per page, in page order: the page object, its content stream, then its links (FS-07 §4.1).</summary>
    Pages,
}

/// <summary>
/// FS-07 §8.3's traversal order, as one table.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a table and not a comment in the emitter.</b> One of the seven slots holds nothing today —
/// XMP, whose ordinal PdfSharp's save-time packet takes, and the last paragraph of these remarks is
/// its record. Four slots have been filled by children that landed, each of which had to insert its
/// objects <em>at its slot</em> rather than wherever its own code happened to run — which is what a
/// sequence re-derived once per child would not have made anyone do.
/// <see cref="Fs07ObjectSlot.ExtGStates"/> was the first:
/// <see cref="PdfSharpEmitter.BeginDoc"/> creates one object per state of the document's table
/// there, and it is empty for a document that paints nothing translucent.
/// <see cref="Fs07ObjectSlot.Fonts"/> is the second: <see cref="PdfSharpEmitter.EmbedFont"/> creates
/// each font's six objects when FS-07 §1's playback embeds it, which is after the catalog and after
/// <c>BeginDoc</c>'s states and before any page, so that slot holds by the same construction
/// (RE-688). <see cref="Fs07ObjectSlot.OutputIntent"/> is the third: <c>BeginDoc</c> creates §7 row
/// 3's two objects — the output-intent dictionary and the ICC stream it names — ahead of the states,
/// in every document and in both profiles, so unlike the other two this slot is never empty (RE-690).
/// <see cref="Fs07ObjectSlot.Images"/> is the fourth:
/// <see cref="PdfSharpEmitter.RegisterImage"/> creates one image XObject per <c>images[]</c> entry
/// FS-07 §6's table can draw — with that image's <c>SMask</c> immediately after it when the payload
/// carries alpha — when FS-07 §1's playback registers it, which is after the fonts and before any
/// page, so this slot holds by the same construction as theirs (RE-1231).
/// <see cref="PdfSharpEmitter.BeginDoc"/> carries the same census against the same slots. A
/// sequence re-derived from the clause once per child is a sequence that will be derived differently
/// once; this is the derivation, done once, with the slot that is still empty named as empty.
/// </para>
/// <para>
/// <b>The mechanism is creation order, and ADR-001 Addendum A arm 5 is why that is enough.</b>
/// PdfSharp numbers objects 1…N in creation order, writes them in that order, renumbers nothing and
/// reuses no free entry, in one xref section. So §8.3 is satisfied <em>by construction</em> — an
/// emitter that creates objects in this order needs no post-pass — which is also §A.6 instruction 4:
/// "create objects in FS-07 §8.3's traversal order and rely on nothing else".
/// </para>
/// <para>
/// <b>Two things a document carries that §8.3 does not list, measured rather than assumed.</b>
/// §8.3's list is a list of the objects an <em>emitter</em> creates, and a PDF has two more that
/// PdfSharp creates for itself: the DocInfo dictionary the trailer's <c>/Info</c> names, and the
/// page-tree node the catalog's <c>/Pages</c> names. Neither is in the clause and neither is this
/// front's to place — <b>and the DocInfo one cannot be placed at all</b>: PdfSharp's
/// <c>PdfDocument</c> constructor creates it before any line of
/// <see cref="PdfSharpEmitter.BeginDoc"/> runs, so it is object 1 in every document this emitter
/// writes. <b>The catalog is not the constructor's — it is created on first access</b>, and that
/// is the correction of an earlier remark here (2026-11-12, measured on the saved bytes, not on the
/// object model): with no access before the first page, PdfSharp created the catalog inside
/// <c>AddPage</c>, so three <c>ExtGState</c> dictionaries added ahead of that call came out
/// numbered 2, 3, 4 and the catalog 5 — and the same reading over a font measured its six objects
/// at 2–7 with the catalog at 8 (RE-688). The earlier remark had measured that touching
/// <c>Internals.Catalog</c> first "changes nothing" and concluded the object already existed; it
/// changed nothing only because nothing was being created in between. <c>BeginDoc</c> now touches
/// the catalog first, on purpose, so a one-page document with <em>n</em> states and <em>m</em>
/// fonts numbers 1 DocInfo, 2 catalog, 3…2+<em>n</em> the ExtGStates, then the 6<em>m</em> objects
/// <see cref="PdfSharpEmitter.EmbedFont"/> adds, then the page tree, the page, its content stream,
/// and the XMP packet last — and a document with neither numbers 1 DocInfo, 2 catalog, 3 page tree,
/// 4 page, 5 content stream, 6 the XMP packet, as before. <b>The consequence for a reader of §8.3 is
/// therefore stated rather than left to be rediscovered:</b> the clause constrains the
/// <em>relative</em> order of the kinds it lists, and <c>Fs07ObjectOrderTests</c> asserts exactly
/// that relative order over the slots that are populated — the catalog ahead of every ExtGState,
/// every ExtGState ahead of every page — with the font slot's own position read off a document that
/// fills it in <c>PdfSharpEmitterFontTests</c>. A test demanding literal object number 1 for the
/// catalog would be asserting something §8.3 does not say and could not be satisfied without
/// reordering a library constructor.
/// </para>
/// <para>
/// <b><see cref="Fs07ObjectSlot.XmpMetadata"/> is a slot whose position is currently not holdable,
/// and this is the record of it.</b> ADR-001 Addendum A arm 4 measured that the catalog's
/// <c>/Metadata</c> is "never ours": PdfSharp generates its own packet <em>at save time</em>, and
/// writing one of our own and pointing the catalog at it leaves ours in the file, orphaned, with the
/// catalog repointed at PdfSharp's — <c>SetPdfA()</c> included. An object created at save time is
/// created after every object an emitter created, so it takes the last number rather than the second.
/// <b>This is not ADR-001 criterion 2 firing.</b> Criterion 2 is byte-level <em>nondeterminism</em>,
/// and where PdfSharp's packet lands is fixed: the same input produces the same number in the same
/// place on every run and both platforms, which is what §8.3 exists to guarantee. The number is
/// asserted by <c>Fs07ObjectOrderTests.The_XMP_slot_is_the_one_PdfSharp_places_and_this_is_where_it_lands</c>
/// and "every run and both platforms" by <c>Fs07DoubleRunGateTests</c>' byte-identity and
/// committed cross-platform digest. What is not held is the clause's <em>ordinal</em>
/// for that one kind. The fix is not an emitter's: it is whoever displaces PdfSharp's packet — the
/// XMP/PDF-A child, criterion 1's territory per §A.5, whose size bound "has not been measured" — and
/// until then filling this slot would mean adding an orphan object to satisfy an assertion, which is
/// a worse answer than a documented one. Recorded in FS-07 §8.3.
/// </para>
/// </remarks>
internal static class Fs07TraversalOrder
{
    /// <summary>The slots, in FS-07 §8.3's order.</summary>
    internal static IReadOnlyList<Fs07ObjectSlot> Slots { get; } =
    [
        Fs07ObjectSlot.Catalog,
        Fs07ObjectSlot.XmpMetadata,
        Fs07ObjectSlot.OutputIntent,
        Fs07ObjectSlot.ExtGStates,
        Fs07ObjectSlot.Fonts,
        Fs07ObjectSlot.Images,
        Fs07ObjectSlot.Pages,
    ];
}
