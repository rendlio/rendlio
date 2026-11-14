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
    /// <summary>The document catalog. First, always, and PdfSharp's to create.</summary>
    Catalog,

    /// <summary>
    /// The XMP metadata packet. <b>Not held at this position yet</b> — see
    /// <see cref="Fs07TraversalOrder"/>'s remarks for the measurement and its owner.
    /// </summary>
    XmpMetadata,

    /// <summary>The sRGB OutputIntent and the ICC profile stream it names (FS-07 §7 row 3). Slot: <c>F-PDF-outputintent</c>.</summary>
    OutputIntent,

    /// <summary>The shared <c>ExtGState</c> objects, in FS-07 §5's ascending-alpha order. Slot: <c>F-PDF-alpha</c>.</summary>
    ExtGStates,

    /// <summary>
    /// The fonts, in <c>DocumentIr.Fonts</c> order, each one's descriptor, font file, CIDSet and
    /// ToUnicode adjacent. Slot: <c>F-PDF-embed-subset</c>.
    /// </summary>
    Fonts,

    /// <summary>The image XObjects, in <c>DocumentIr.Images</c> order. Slot: <c>F-PDF-images</c> (FS-07 OPEN-7).</summary>
    Images,

    /// <summary>Per page, in page order: the page object, then its content stream.</summary>
    Pages,
}

/// <summary>
/// FS-07 §8.3's traversal order, as one table.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a table and not a comment in the emitter.</b> Five of the seven slots hold nothing today —
/// XMP, OutputIntent + ICC, ExtGStates, fonts, images. <b>Four</b> of those five belong to siblings
/// that have not landed (OutputIntent, ExtGStates, fonts, images), and each of those children has to
/// insert objects <em>at its slot</em> rather than wherever its own code happens to run; the fifth is
/// XMP, whose ordinal PdfSharp's save-time packet takes — a different case, and the last paragraph
/// of these remarks is its record.
/// <see cref="PdfSharpEmitter.BeginDoc"/> carries the same census against the same five slots. A
/// sequence re-derived from the clause once per child is a sequence that will be derived differently
/// once; this is the derivation, done once, with the slots that are still empty named as empty.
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
/// <c>PdfDocument</c> constructor creates it, before it creates the catalog and before any line of
/// <see cref="PdfSharpEmitter.BeginDoc"/> runs, so a one-page document numbers 1 DocInfo, 2
/// catalog, 3 page tree, 4 page, 5 content stream, 6 the XMP packet. That was measured by
/// reordering <c>BeginDoc</c> and re-reading the file, not assumed: touching
/// <c>Internals.Catalog</c> first changes nothing, because both objects already exist by then.
/// <b>The consequence for a reader of §8.3 is therefore stated rather than left to be
/// rediscovered:</b> the clause constrains the <em>relative</em> order of the kinds it lists, and
/// <c>Fs07ObjectOrderTests</c> asserts exactly that relative order over the slots that are
/// populated. A test demanding literal object number 1 for the catalog would be asserting something
/// §8.3 does not say and could not be satisfied without reordering a library constructor.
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
