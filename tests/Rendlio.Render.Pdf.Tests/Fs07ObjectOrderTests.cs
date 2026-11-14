using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §8.3: the fixed traversal order, the xref written in object-number order, no free-list
/// reuse, a single xref section and no incremental updates.
/// </summary>
/// <remarks>
/// <para>
/// <b>The order is asserted by parsing the produced file, not by trusting the code that wrote
/// it.</b> <see cref="PdfFile"/> walks the xref table itself and separately scans the file for
/// <c>N 0 obj</c> headers, and <see cref="The_xref_agrees_with_the_objects_actually_in_the_file"/>
/// compares the two — so the claim rests on the file's own table of contents matching the file's own
/// contents, with the emitter's <c>PdfBytes</c> reader taking no part.
/// </para>
/// <para>
/// <b>What §8.3 constrains, exactly.</b> Its list is of the objects an emitter creates, and a
/// document carries two more: PdfSharp's constructor makes the DocInfo dictionary and the catalog
/// before any line of <c>BeginDoc</c> runs, and the page-tree node appears with the first page.
/// Neither is in the clause. So these tests assert the <em>relative</em> order of the kinds §8.3
/// lists — which is what it says — and <c>Fs07TraversalOrder</c>'s remarks carry the measurement
/// and the numbers. A test demanding object number 1 for the catalog would be asserting something
/// the clause does not contain and could not be satisfied without reordering a library constructor.
/// </para>
/// </remarks>
public class Fs07ObjectOrderTests
{
    /// <summary>The two-page fixture: one page cannot show that §8.3's per-page pair interleaves.</summary>
    private const string Fixture = "PDF/deterministic-double-run";

    [Fact]
    public void The_slot_table_is_FS_07_8_3s_sequence()
    {
        // Fs07TraversalOrder is the derivation, done once, that four unlanded siblings will each
        // insert objects into. If the table itself drifted, every child after the first would place
        // its objects by a different reading of the clause and nothing here would notice.
        Assert.Equal(
            [
                Fs07ObjectSlot.Catalog,
                Fs07ObjectSlot.XmpMetadata,
                Fs07ObjectSlot.OutputIntent,
                Fs07ObjectSlot.ExtGStates,
                Fs07ObjectSlot.Fonts,
                Fs07ObjectSlot.Images,
                Fs07ObjectSlot.Pages,
            ],
            Fs07TraversalOrder.Slots);

        // And the enum has no eighth member hiding behind the list: a slot declared but left out of
        // the table would be a slot no child could find.
        Assert.Equal(Enum.GetValues<Fs07ObjectSlot>().Length, Fs07TraversalOrder.Slots.Count);
        Assert.Equal(Enum.GetValues<Fs07ObjectSlot>(), Fs07TraversalOrder.Slots);
    }

    [Fact]
    public void The_catalog_precedes_every_page_and_every_content_stream()
    {
        // §8.3's first listed kind against its last. The two slots between them that are populated
        // today are the pages' pair; the four that are not are asserted absent below, so this is the
        // whole of the clause that the tree can currently reach.
        var file = new PdfFile(PdfEmission.Emit(Fixture));

        IReadOnlyList<PdfObject> pages = Kind(file, "Page");
        IReadOnlyList<PdfObject> contents = ContentStreams(file);

        Assert.NotEmpty(pages);
        Assert.All(pages, page => Assert.True(
            file.Catalog.Number < page.Number,
            $"the catalog is object {file.Catalog.Number.ToString(CultureInfo.InvariantCulture)} and a page is {page.Number.ToString(CultureInfo.InvariantCulture)}"));
        Assert.All(contents, content => Assert.True(
            file.Catalog.Number < content.Number,
            $"the catalog is object {file.Catalog.Number.ToString(CultureInfo.InvariantCulture)} and a content stream is {content.Number.ToString(CultureInfo.InvariantCulture)}"));
    }

    [Fact]
    public void Each_page_object_is_immediately_followed_by_its_own_content_stream()
    {
        // §8.3's tail, verbatim: "then per page: page object, content stream". The pairing is what a
        // second page separates — an emitter that created both page objects and then both content
        // streams would satisfy "pages before contents" and fail this.
        DocumentIr document = PdfEmission.Input(Fixture);
        var file = new PdfFile(PdfEmission.Emit(document));

        IReadOnlyList<PdfObject> pages = Kind(file, "Page");
        Assert.Equal(document.Pages.Count, pages.Count);

        for (int index = 0; index < pages.Count; index++)
        {
            PdfObject page = pages[index];

            // The /Contents reference is read out of the page object, so this checks the pairing the
            // file declares rather than an assumed adjacency of numbers.
            string contents = page.Name("/Contents") ?? ReferenceNumberText(page);
            Assert.Equal(
                (page.Number + 1).ToString(CultureInfo.InvariantCulture),
                contents);

            if (index + 1 < pages.Count)
            {
                Assert.Equal(page.Number + 2, pages[index + 1].Number);
            }
        }
    }

    [Fact]
    public void The_pages_come_out_in_the_documents_page_order()
    {
        // §8.3 says pages, and FS-08 §3 says the document's array order is the page order. A pair of
        // pages with different /MediaBox sides is what tells them apart, which is why the fixture's
        // two pages are landscape and portrait.
        DocumentIr document = PdfEmission.Input(Fixture);
        var file = new PdfFile(PdfEmission.Emit(document));

        IReadOnlyList<PdfObject> pages = Kind(file, "Page");

        for (int index = 0; index < document.Pages.Count; index++)
        {
            IrPage expected = document.Pages[index];
            Assert.Contains(
                MediaBox(expected.WidthPt, expected.HeightPt),
                pages[index].Body,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_four_unlanded_slots_are_absent_rather_than_placeheld()
    {
        // What keeps §8.3's middle available. An emitter that created a placeholder for OutputIntent
        // or an ExtGState table would put an object between the catalog and the first page that no
        // clause asks for, and the sibling that fills the slot would then have two things to
        // reconcile. Nothing is created for them, so the positions are free.
        //
        // FOUR slots, FIVE object kinds, and the mismatch is not a slip: the Fonts slot is two kinds
        // (Font and FontDescriptor) because §8.3 puts a font's descriptor adjacent to it, and the
        // Images slot is XObject. The fifth empty slot, XmpMetadata, is NOT here — PdfSharp fills it
        // at save time and The_XMP_slot_is_the_one_PdfSharp_places_and_this_is_where_it_lands is
        // where that one is measured.
        var file = new PdfFile(PdfEmission.Emit(Fixture));

        Assert.Empty(Kind(file, "OutputIntent"));
        Assert.Empty(Kind(file, "ExtGState"));
        Assert.Empty(Kind(file, "Font"));
        Assert.Empty(Kind(file, "FontDescriptor"));
        Assert.Empty(Kind(file, "XObject"));
    }

    [Fact]
    public void The_XMP_slot_is_the_one_PdfSharp_places_and_this_is_where_it_lands()
    {
        // The measured exception to §8.3's ordinal, recorded on Fs07TraversalOrder and in FS-07
        // §8.3 itself. ADR-001 Addendum A arm 4: the catalog's /Metadata is never ours — PdfSharp
        // generates the packet at save time, so it is created after everything an emitter created
        // and takes the LAST object number rather than the second.
        //
        // This is not ADR-001 criterion 2 firing: where it lands is fixed, which is what §8.3 exists
        // to guarantee, and the double-run gate is what says so. The test exists so that the day
        // PdfSharp stops doing this — or the XMP child displaces the packet — the change is a red
        // test with this comment on it rather than a silent improvement nobody records.
        var file = new PdfFile(PdfEmission.Emit(Fixture));
        PdfObject packet = Assert.IsType<PdfObject>(file.XmpMetadata);

        Assert.Equal("Metadata", packet.Type);
        Assert.Equal(file.Objects[^1].Number, packet.Number);
        Assert.True(
            packet.Number > file.Catalog.Number,
            "the packet is before the catalog, which is neither §8.3's order nor the measured one");
    }

    [Fact]
    public void The_xref_agrees_with_the_objects_actually_in_the_file()
    {
        // The cross-check that makes PdfFile an oracle rather than a parser: the xref's in-use
        // entries, in object-number order, against the `N 0 obj` headers scanned off the file with
        // the xref ignored. Reading each object also asserts arm 6's check — every entry's offset
        // lands on its own header — because PdfFile does that while constructing.
        var file = new PdfFile(PdfEmission.Emit(Fixture));

        Assert.Equal(file.Objects.Select(o => o.Number), file.ScannedObjectNumbers);

        // "xref written in object-number order" — the numbers are 1..N with no gap, which is also
        // what says nothing was renumbered.
        Assert.Equal(Enumerable.Range(1, file.Objects.Count), file.Objects.Select(o => o.Number));
    }

    [Fact]
    public void There_is_one_xref_section_no_free_reuse_and_no_incremental_update()
    {
        // §8.3's last sentence, one clause per assertion. A second `xref` keyword or a /Prev in the
        // trailer is an incremental update; a free entry other than object 0's mandatory free-list
        // head is a reused slot.
        var file = new PdfFile(PdfEmission.Emit(Fixture));

        Assert.Equal(1, file.XrefSections);
        Assert.Equal(0, file.FreeEntries);
        Assert.DoesNotContain("/Prev", file.Trailer, StringComparison.Ordinal);
        Assert.StartsWith("%PDF-1.", file.Header, StringComparison.Ordinal);
    }

    /// <summary>Every object of one <c>/Type</c>, in object-number order.</summary>
    /// <param name="file">The file.</param>
    /// <param name="type">The type name without its slash.</param>
    /// <returns>The objects.</returns>
    private static IReadOnlyList<PdfObject> Kind(PdfFile file, string type) =>
        [.. file.Objects.Where(o => string.Equals(o.Type, type, StringComparison.Ordinal))];

    /// <summary>
    /// The content streams: the stream-bearing objects with no <c>/Type</c>, which is what a
    /// content stream is (ISO 32000-1 Table 30 gives it no type key).
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The objects.</returns>
    private static IReadOnlyList<PdfObject> ContentStreams(PdfFile file) =>
        [.. file.Objects.Where(o => o.HasStream && o.Type is null)];

    /// <summary>The object number a page's <c>/Contents</c> references, as text.</summary>
    /// <param name="page">The page object.</param>
    /// <returns>The number.</returns>
    private static string ReferenceNumberText(PdfObject page)
    {
        System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(
            page.Body,
            @"/Contents\s+(\d+)\s+\d+\s+R",
            System.Text.RegularExpressions.RegexOptions.None);

        Assert.True(match.Success, "the page object carries no /Contents reference: " + page.Body);
        return match.Groups[1].Value;
    }

    /// <summary>The <c>/MediaBox</c> text for one page size, in the spelling PdfSharp writes.</summary>
    /// <param name="widthPt">Width, pt.</param>
    /// <param name="heightPt">Height, pt.</param>
    /// <returns>The array text.</returns>
    private static string MediaBox(double widthPt, double heightPt) => string.Create(
        CultureInfo.InvariantCulture,
        $"/MediaBox[0 0 {widthPt} {heightPt}]");
}
