using System.Globalization;
using System.Text.RegularExpressions;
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
/// document carries two more: PdfSharp's constructor makes the DocInfo dictionary before any line
/// of <c>BeginDoc</c> runs, and the page-tree node appears with the first page. Neither is in the
/// clause. The catalog is in it, first, and PdfSharp creates that one on first access — so
/// <c>BeginDoc</c> touches it before any slot holds an object, and
/// <see cref="The_ExtGState_objects_take_section_8_3s_slot_between_the_catalog_and_the_first_page"/>
/// is the row that would red if it stopped. So these tests assert the <em>relative</em> order of the
/// kinds §8.3 lists — which is what it says — and <c>Fs07TraversalOrder</c>'s remarks carry the
/// measurement and the numbers. A test demanding object number 1 for the catalog would be asserting
/// something the clause does not contain and could not be satisfied without reordering a library
/// constructor.
/// </para>
/// <para>
/// <b>Two fixtures, because one slot needs a document that fills it.</b> <c>PDF/deterministic-double-run</c>
/// is opaque and two pages long: it shows the per-page pair interleaving and shows §5's slot
/// <em>empty</em>. <c>PDF/alpha-extgstate</c> paints three alphas on one page: it is the one fixture
/// in the tree whose document populates <see cref="Fs07ObjectSlot.ExtGStates"/>, so the slot's
/// position, its order and its objects' contents are read off that file.
/// </para>
/// </remarks>
public class Fs07ObjectOrderTests
{
    /// <summary>The two-page fixture: one page cannot show that §8.3's per-page pair interleaves.</summary>
    private const string Fixture = "PDF/deterministic-double-run";

    /// <summary>The one-page fixture whose document paints translucently, so FS-07 §5's slot is populated.</summary>
    private const string AlphaFixture = SpecFixtures.AlphaExtGState;

    /// <summary>FS-07, whose §8 item 3 is the sentence <c>Fs07TraversalOrder</c> transcribes.</summary>
    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    /// <summary>The opening words of FS-07 §8's third item, which is §8.3.</summary>
    private const string TraversalItem = "3. Object numbers assigned in a fixed traversal order:";

    /// <summary>The words §8.3's sentence spells each slot with, in the table's own order.</summary>
    private static readonly (Fs07ObjectSlot Slot, string Word)[] ClauseWords =
    [
        (Fs07ObjectSlot.Catalog, "catalog"),
        (Fs07ObjectSlot.XmpMetadata, "XMP metadata"),
        (Fs07ObjectSlot.OutputIntent, "OutputIntent"),
        (Fs07ObjectSlot.ExtGStates, "ExtGStates"),
        (Fs07ObjectSlot.Fonts, "fonts in `fonts[]` order"),
        (Fs07ObjectSlot.Images, "images in `images[]` order"),
        (Fs07ObjectSlot.Pages, "page object"),
    ];

    [Fact]
    public void The_slot_table_is_FS_07_8_3s_sequence()
    {
        // Fs07TraversalOrder is the derivation, done once, that every child filling a slot inserts
        // its objects into. If the table itself drifted, every child after the first would place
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
    public void The_slot_table_is_still_the_sequence_FS_07_8_3_spells()
    {
        // The row above holds Fs07TraversalOrder against a second transcription of the list, which
        // catches a drift in the TABLE and cannot catch a drift in the CLAUSE. Both copies live in
        // this repository and neither reads the document that states the requirement, so a sibling
        // that reordered §8.3's kinds — an OutputIntent moved behind the ExtGStates, say — would
        // leave the table, this class and the emitter all agreeing with each other about an order
        // the FS no longer asks for. This row reads the sentence itself.
        string clause = TraversalSentence(out string item);

        // Control: the clause found is the one that governs this table. A §8.3 rewritten to name a
        // different implementation would otherwise pass the word order below while the sequence it
        // constrains had moved somewhere else.
        Assert.Contains("src/Rendlio.Render.Pdf/Fs07TraversalOrder.cs", item, StringComparison.Ordinal);
        Assert.Contains("tests/Rendlio.Render.Pdf.Tests/Fs07ObjectOrderTests.cs", item, StringComparison.Ordinal);

        // The map is held to the table rather than written beside it, so a slot added to
        // Fs07TraversalOrder without a word here is a red row and not a silently unchecked slot.
        Assert.Equal(Fs07TraversalOrder.Slots, ClauseWords.Select(static row => row.Slot));

        int previous = -1;
        foreach ((Fs07ObjectSlot slot, string word) in ClauseWords)
        {
            int at = clause.IndexOf(word, StringComparison.Ordinal);

            Assert.True(
                at >= 0,
                $"FS-07 §8.3's traversal sentence no longer spells {slot} as \"{word}\": {clause}");
            Assert.True(
                at > previous,
                $"FS-07 §8.3 lists {slot} out of the order Fs07TraversalOrder.Slots holds it in. The "
                + "clause is the requirement — move the table and the emitter to it rather than "
                + $"re-ordering the words here: {clause}");

            previous = at;
        }
    }

    [Theory]
    [InlineData(Fixture)]
    [InlineData(AlphaFixture)]
    public void The_catalog_precedes_every_page_and_every_content_stream(string fixtureId)
    {
        // §8.3's first listed kind against its last, over both fixtures: the slot between them that
        // is populated in the alpha one has its own rows below, and the three neither fixture fills
        // are asserted absent. Neither of these two documents names a font, so the fourth landed
        // slot is read in PdfSharpEmitterFontTests rather than here.
        var file = new PdfFile(PdfEmission.Emit(fixtureId));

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
    public void The_per_page_pairing_and_the_xref_hold_past_object_number_nine()
    {
        // Every row in this file runs on a document of one or two pages, so the pairing, the xref's
        // subsection header and the emitter's own post-save reader are asserted only against files
        // in which no object number has two digits. Twelve pages number the objects to 28, which is
        // the width at which a prefix match ("1 0 obj" found inside "12 0 obj"), a mis-read
        // subsection count or a single-digit assumption in the walk to the metadata object would
        // first show. UuidsVerified is asserted for that last one: PdfBytes resolves /Root and
        // /Metadata by number, and here the packet it has to reach is object 28.
        DocumentIr document = ManyPages(12);

        using var emitter = new PdfSharpEmitter(document);
        byte[] pdf = PdfEmission.Play(
            document,
            PdfEmission.DeterministicMeta(document),
            deterministic: true,
            emitter);

        Assert.Equal(2, emitter.UuidsVerified);

        var file = new PdfFile(pdf);
        IReadOnlyList<PdfObject> pages = Kind(file, "Page");
        Assert.Equal(document.Pages.Count, pages.Count);
        Assert.Contains(pages, page => page.Number > 9);

        for (int index = 0; index < pages.Count; index++)
        {
            PdfObject page = pages[index];
            Assert.Equal(
                (page.Number + 1).ToString(CultureInfo.InvariantCulture),
                page.Name("/Contents") ?? ReferenceNumberText(page));

            if (index + 1 < pages.Count)
            {
                Assert.Equal(page.Number + 2, pages[index + 1].Number);
            }
        }

        // The file's own table of contents against its contents, and §8.3's last sentence, at a
        // width where the xref's own entry count is two digits as well.
        Assert.Equal(file.Objects.Select(o => o.Number), file.ScannedObjectNumbers);
        Assert.Equal(Enumerable.Range(1, file.Objects.Count), file.Objects.Select(o => o.Number));
        Assert.Equal(1, file.XrefSections);
        Assert.Equal(0, file.FreeEntries);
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
    public void The_slots_this_document_does_not_populate_are_absent_rather_than_placeheld_and_it_holds_no_ExtGState_no_font_and_no_image()
    {
        // What keeps §8.3's middle available. An emitter that created a placeholder for a slot
        // this document does not fill would put an object between the catalog and the first page
        // that no clause asks for. Nothing is created for any of them, so the positions stay free.
        //
        // EVERY slot read here is LANDED and simply not populated by THIS document, which is the
        // stronger property: emptiness by construction rather than by absence of code. Images is
        // the newest of them (RE-1231): RegisterImage creates an XObject per images[] entry §6's
        // table can draw, and this document declares none, so the slot holds nothing —
        // ImageDocumentShapeTests is where a document WITH an image is read for that slot's
        // position. Fonts is two object kinds (Font and FontDescriptor) because §8.3 puts
        // a font's descriptor adjacent to it, and this fixture has no fonts[] entry, so neither kind
        // appears; PdfSharpEmitterFontTests is where a document WITH a font is read for that slot's
        // position. XmpMetadata is NOT here — PdfSharp places the object at save time and
        // The_XMP_slot_is_the_one_PdfSharp_places_and_this_is_where_it_lands is where that one is
        // measured. OutputIntent is no longer here either: RE-690 filled it, in every document and
        // in both profiles, and The_output_intent_pair_takes_section_8_3s_slot below is where its
        // position is read.
        var file = new PdfFile(PdfEmission.Emit(Fixture));

        Assert.Empty(Kind(file, "Font"));
        Assert.Empty(Kind(file, "FontDescriptor"));
        Assert.Empty(Kind(file, "XObject"));

        // ExtGStates is a LANDED slot that is empty for THIS document: FS-07 §5 mints a state per
        // distinct alpha below 255 and this fixture paints none, so no object is created, no page
        // names one, and — because an empty dictionary would be bytes no clause asks for — no page
        // carries a /Resources entry at all. §5's dictionaries carry no /Type (PdfExtGState's
        // remarks say why), so this kind cannot be read off a /Type key the way the four above are;
        // what an ExtGState leaves in a file is its `/ca` operand key and the resource entry that
        // names it, and both are what is asserted absent.
        Assert.All(file.Objects, o => Assert.False(Regex.IsMatch(o.Body, @"/ca\s", RegexOptions.None), "an object carries an ExtGState operand: " + o.Body));
        Assert.All(Kind(file, "Page"), page => Assert.DoesNotContain("/ExtGState", page.Body, StringComparison.Ordinal));
        Assert.All(Kind(file, "Page"), page => Assert.DoesNotContain("/Resources", page.Body, StringComparison.Ordinal));
    }

    [Fact]
    public void The_output_intent_pair_takes_section_8_3s_slot_between_the_catalog_and_the_ExtGStates()
    {
        // §8.3's traversal is "catalog, XMP metadata, OutputIntent + ICC stream, ExtGStates, fonts,
        // images, then per page …", and the pair's position is the part of it RE-690 filled. Read as
        // the relative order the clause states rather than as literal numbers, for the reason
        // Fs07TraversalOrder's remarks give: the DocInfo dictionary and the page-tree node are
        // objects §8.3 does not list, so an assertion on an ordinal would be asserting something the
        // clause does not contain.
        //
        // Read over the fixture that fills BOTH slots, so "OutputIntent before ExtGStates" is a
        // comparison rather than a vacuous truth over a document with no states.
        DocumentIr document = PdfEmission.Input(AlphaFixture);
        var file = new PdfFile(PdfEmission.Emit(AlphaFixture));

        PdfObject intent = Assert.Single(Kind(file, "OutputIntent"));
        int catalog = Assert.Single(Kind(file, "Catalog")).Number;

        // The ICC stream is the object the intent names, and §8.3 puts it immediately after: the
        // two are consecutive, in that order, which is what "OutputIntent + ICC stream" says.
        PdfObject profile = PdfFontObjects.Referenced(file, intent, "/DestOutputProfile");
        Assert.Equal(intent.Number + 1, profile.Number);
        Assert.True(catalog < intent.Number, "the catalog is not ahead of the output intent");

        // Every ExtGState after the pair, and every page after those. The states carry no /Type, so
        // they are found by their own operand key the way the emptiness row above finds their
        // absence.
        int[] states =
        [
            .. file.Objects
                .Where(static candidate => Regex.IsMatch(candidate.Body, @"/ca\s", RegexOptions.None))
                .Select(static candidate => candidate.Number),
        ];

        Assert.NotEmpty(states);
        Assert.All(states, state => Assert.True(state > profile.Number, $"ExtGState {state} is ahead of the ICC stream"));
        Assert.All(
            Kind(file, "Page"),
            page => Assert.True(page.Number > profile.Number, $"page {page.Number} is ahead of the ICC stream"));
        Assert.Equal(document.Pages.Count, Kind(file, "Page").Count);
    }

    [Fact]
    public void The_ExtGState_objects_take_section_8_3s_slot_between_the_catalog_and_the_first_page()
    {
        // The slot §8.3 reserves between the XMP and OutputIntent positions and the fonts, read back
        // the way the clause states it: the catalog ahead of every ExtGState, the ExtGStates in §5's
        // order, every page after them. The page-tree node PdfSharp creates with the first page is
        // not in the clause and is not asserted; every relative order the clause DOES state is. This
        // is also the row that would red if BeginDoc stopped touching the catalog before creating
        // these objects — measured on the saved bytes: PdfSharp creates the catalog on first access,
        // and with nothing touching it the three dictionaries came out numbered 2, 3, 4 and the
        // catalog 5.
        DocumentIr document = PdfEmission.Input(AlphaFixture);
        var file = new PdfFile(PdfEmission.Emit(document));

        PdfObject page = Assert.Single(Kind(file, "Page"));
        IReadOnlyList<(string Name, int Number)> named = ExtGStateReferences(page);

        // The names are the table's, in the table's order — FS-07 §5's ascending alpha — so the
        // object numbers ascend with the alphas by construction, and there is no gap: three states,
        // three consecutive numbers, nothing of another kind between them.
        IReadOnlyList<PdfExtGState> states = PdfExtGStateTable.Collect(document).States;
        Assert.NotEmpty(states);
        Assert.Equal(states.Select(state => state.Name), named.Select(entry => entry.Name));

        int[] numbers = [.. named.Select(entry => entry.Number)];
        Assert.Equal(Enumerable.Range(numbers[0], numbers.Length), numbers);
        Assert.True(
            file.Catalog.Number < numbers[0],
            $"the catalog is object {file.Catalog.Number.ToString(CultureInfo.InvariantCulture)} and the first ExtGState is {numbers[0].ToString(CultureInfo.InvariantCulture)}: §8.3 puts the catalog first");
        Assert.True(
            numbers[^1] < page.Number,
            $"the last ExtGState is object {numbers[^1].ToString(CultureInfo.InvariantCulture)} and the page is {page.Number.ToString(CultureInfo.InvariantCulture)}: §8.3 puts the ExtGStates before the pages");

        // And every reference resolves to an object the xref lists — PdfSharp compacts an
        // unreferenced object away at save time, so a dangling name here would be the sign that the
        // resources and the objects had parted.
        foreach ((string name, int number) in named)
        {
            PdfObject state = file.Object(number);
            Assert.True(Regex.IsMatch(state.Body, @"/ca\s", RegexOptions.None), name + " references an object that is not an ExtGState: " + state.Body);
        }
    }

    [Fact]
    public void Each_ExtGState_object_is_the_tables_dictionary_token_for_token()
    {
        // FS-07 §5's object is `<< /ca a/255 /CA a/255 >>` and nothing else. PdfExtGState.DictionaryText
        // is that spelling and expected.extgstates.txt pins it; the document layer consumes the
        // table's two operands and composes nothing, while the delimiters and the white space
        // between the entries are PdfSharp's (FS-07 §2). So the comparison is over TOKENS, which is
        // what a PDF lexer sees: a PdfReal that re-spelled 0.5020 as 0.502, a third key, or a /Type
        // would red it, and a line break where the golden has a space does not.
        DocumentIr document = PdfEmission.Input(AlphaFixture);
        var file = new PdfFile(PdfEmission.Emit(document));

        IReadOnlyList<PdfExtGState> states = PdfExtGStateTable.Collect(document).States;
        IReadOnlyList<(string Name, int Number)> named = ExtGStateReferences(Assert.Single(Kind(file, "Page")));
        Assert.Equal(states.Count, named.Count);

        for (int index = 0; index < states.Count; index++)
        {
            Assert.Equal(states[index].Name, named[index].Name);
            Assert.Equal(Tokens(states[index].DictionaryText), DictionaryTokens(file.Object(named[index].Number)));
        }

        // The operands are the fixture's three rounding cases, so a drift in the alpha rule shows
        // here in the file and not only in the listing golden.
        Assert.Equal(
            ["0.1255", "0.5020", "0.7529"],
            named.Select(entry => DictionaryTokens(file.Object(entry.Number))[2]));
    }

    [Fact]
    public void Every_page_names_every_state_and_each_state_is_one_object_shared_by_the_pages()
    {
        // FS-07 §5's "one shared ExtGState per distinct alpha" is a statement about the DOCUMENT,
        // and the document half has to say so too: three pages painting two alphas own two objects
        // between them, every page's /Resources /ExtGState names both under the same numbers, and
        // page one's /GS2 and page three's are one object. A table collected per page would give
        // three pages three resource dictionaries that are each self-consistent and collectively
        // wrong; Fs07AlphaAcrossPagesTests makes the operand half of this claim over the same
        // shape, and this is the object half, read out of a whole document.
        DocumentIr document = ThreePages();
        var file = new PdfFile(PdfEmission.Emit(document));

        IReadOnlyList<PdfObject> pages = Kind(file, "Page");
        Assert.Equal(3, pages.Count);

        IReadOnlyList<(string Name, int Number)> first = ExtGStateReferences(pages[0]);
        Assert.Equal(["/GS1", "/GS2"], first.Select(entry => entry.Name));
        Assert.All(pages, page => Assert.Equal(first, ExtGStateReferences(page)));

        // Two objects, not six: each state is created once, in BeginDoc, ahead of every page.
        Assert.Equal(2, file.Objects.Count(o => Regex.IsMatch(o.Body, @"/ca\s", RegexOptions.None)));
        Assert.All(first, entry => Assert.True(entry.Number < pages[0].Number, "an ExtGState was created after the first page"));
    }

    [Fact]
    public void Twelve_states_keep_the_names_and_their_objects_ascending_together_past_GS9()
    {
        // FS-07 §5 names the states GS1, GS2, … in ascending-alpha order, and §8.3 puts them in one
        // slot in that order. At nine states or fewer — which is every fixture and every row above,
        // the alpha fixture having three — a name's lexical order and its numeric order agree, so a
        // document half that ordered these by anything text-shaped would look right: /GS10 ahead of
        // /GS2 is a legal PDF and the wrong order. Twelve is the smallest count that tells the two
        // apart, and it is the count at which the objects' numbers are two digits as well.
        DocumentIr document = TwelveAlphas();

        var file = new PdfFile(PdfEmission.Emit(document));
        IReadOnlyList<PdfExtGState> states = PdfExtGStateTable.Collect(document).States;
        Assert.Equal(12, states.Count);

        PdfObject page = Assert.Single(Kind(file, "Page"));
        IReadOnlyList<(string Name, int Number)> named = ExtGStateReferences(page);

        Assert.Equal(states.Select(state => state.Name), named.Select(entry => entry.Name));
        Assert.Equal("/GS10", named[9].Name);
        Assert.Equal("/GS12", named[^1].Name);

        int[] numbers = [.. named.Select(entry => entry.Number)];
        Assert.Equal(Enumerable.Range(numbers[0], states.Count), numbers);
        Assert.True(
            file.Catalog.Number < numbers[0],
            $"the catalog is object {file.Catalog.Number.ToString(CultureInfo.InvariantCulture)} and the first ExtGState is {numbers[0].ToString(CultureInfo.InvariantCulture)}");
        Assert.True(
            numbers[^1] < page.Number,
            $"the last ExtGState is object {numbers[^1].ToString(CultureInfo.InvariantCulture)} and the page is {page.Number.ToString(CultureInfo.InvariantCulture)}");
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

    [Theory]
    [InlineData(Fixture)]
    [InlineData(AlphaFixture)]
    public void The_xref_agrees_with_the_objects_actually_in_the_file(string fixtureId)
    {
        // The cross-check that makes PdfFile an oracle rather than a parser: the xref's in-use
        // entries, in object-number order, against the `N 0 obj` headers scanned off the file with
        // the xref ignored. Reading each object also asserts arm 6's check — every entry's offset
        // lands on its own header — because PdfFile does that while constructing. Over both
        // fixtures, because the alpha one is the document in which objects are added before the
        // first page, and PdfSharp's save renumbers after compacting — a gap or a reordering would
        // show here first.
        var file = new PdfFile(PdfEmission.Emit(fixtureId));

        Assert.Equal(file.Objects.Select(o => o.Number), file.ScannedObjectNumbers);

        // "xref written in object-number order" — the numbers are 1..N with no gap, which is also
        // what says nothing was renumbered.
        Assert.Equal(Enumerable.Range(1, file.Objects.Count), file.Objects.Select(o => o.Number));
    }

    [Theory]
    [InlineData(Fixture)]
    [InlineData(AlphaFixture)]
    public void There_is_one_xref_section_no_free_reuse_and_no_incremental_update(string fixtureId)
    {
        // §8.3's last sentence, one clause per assertion. A second `xref` keyword or a /Prev in the
        // trailer is an incremental update; a free entry other than object 0's mandatory free-list
        // head is a reused slot.
        var file = new PdfFile(PdfEmission.Emit(fixtureId));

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
        PdfStreams.PageContents(file);

    /// <summary>The object number a page's <c>/Contents</c> references, as text.</summary>
    /// <param name="page">The page object.</param>
    /// <returns>The number.</returns>
    private static string ReferenceNumberText(PdfObject page)
    {
        Match match = Regex.Match(page.Body, @"/Contents\s+(\d+)\s+\d+\s+R", RegexOptions.None);

        Assert.True(match.Success, "the page object carries no /Contents reference: " + page.Body);
        return match.Groups[1].Value;
    }

    /// <summary>
    /// A page's <c>/Resources /ExtGState</c> entries — name and referenced object number — in the
    /// order the page declares them.
    /// </summary>
    /// <param name="page">The page object.</param>
    /// <returns>The entries; the assertion fails when the page carries no such dictionary.</returns>
    private static IReadOnlyList<(string Name, int Number)> ExtGStateReferences(PdfObject page)
    {
        // The ExtGState dictionary holds references only, so the first `>>` after it closes it.
        Match dictionary = Regex.Match(page.Body, @"/ExtGState\s*<<(?<entries>.*?)>>", RegexOptions.Singleline);
        Assert.True(dictionary.Success, "the page carries no /Resources /ExtGState dictionary: " + page.Body);

        return
        [
            .. Regex.Matches(dictionary.Groups["entries"].Value, @"(/GS\d+)\s+(\d+)\s+0\s+R", RegexOptions.None)
                .Select(match => (match.Groups[1].Value, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))),
        ];
    }

    /// <summary>The tokens of an object's dictionary, <c>&lt;&lt;</c> through <c>&gt;&gt;</c>, header and <c>endobj</c> excluded.</summary>
    /// <param name="dictionary">The object.</param>
    /// <returns>The tokens, white space discarded.</returns>
    private static string[] DictionaryTokens(PdfObject dictionary)
    {
        int open = dictionary.Body.IndexOf("<<", StringComparison.Ordinal);
        int close = dictionary.Body.LastIndexOf(">>", StringComparison.Ordinal);
        Assert.True(open >= 0 && close > open, "the object is not a dictionary: " + dictionary.Body);

        return Tokens(dictionary.Body[open..(close + 2)]);
    }

    /// <summary>
    /// A dictionary's text as tokens: the two delimiters and every white-space-separated item,
    /// which is how a PDF lexer reads it whatever the producer's layout.
    /// </summary>
    /// <param name="dictionary">The dictionary text.</param>
    /// <returns>The tokens.</returns>
    private static string[] Tokens(string dictionary) =>
        dictionary
            .Replace("<<", " << ", StringComparison.Ordinal)
            .Replace(">>", " >> ", StringComparison.Ordinal)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// A synthetic three-page document painting two alphas in the order 0x80 · 0x20 · 0x80 — the
    /// shape <c>Fs07AlphaAcrossPagesTests</c> uses, so page one's state is named by an alpha only
    /// page two paints and the outer pages share one state.
    /// </summary>
    /// <returns>The document.</returns>
    private static DocumentIr ThreePages()
    {
        static IrPage Page(byte alpha) => new(10.0, 10.0, [new IrFillRectOp(new IrRect(1.0, 2.0, 3.0, 4.0), ((uint)alpha << 8) | alpha)]);

        return new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            [Page(0x80), Page(0x20), Page(0x80)]);
    }

    /// <summary>
    /// A synthetic opaque document of many pages, each one point wider than the last so the page
    /// order stays readable off the <c>/MediaBox</c> arrays.
    /// </summary>
    /// <param name="count">How many pages.</param>
    /// <returns>The document.</returns>
    private static DocumentIr ManyPages(int count) => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
        [],
        [],
        [
            .. Enumerable.Range(0, count).Select(index => new IrPage(
                100.0 + index,
                200.0,
                [new IrFillRectOp(new IrRect(0.0, 0.0, 10.0, 10.0), 0xFFFFFFFFu)])),
        ]);

    /// <summary>
    /// A synthetic one-page document painting twelve distinct alphas in ascending order, so FS-07
    /// §5's table mints twelve states and the tenth of them is the first with a two-digit name.
    /// </summary>
    /// <returns>The document.</returns>
    private static DocumentIr TwelveAlphas() => new(
        IrJson.IrVersion,
        new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
        [],
        [],
        [
            new IrPage(
                200.0,
                100.0,
                [
                    .. Enumerable.Range(0, 12).Select(index => new IrFillRectOp(
                        new IrRect(index, 0.0, 5.0, 5.0),
                        0x4472C400u | (uint)(10 + (index * 15)))),
                ]),
        ]);

    /// <summary>The <c>/MediaBox</c> text for one page size, in the spelling PdfSharp writes.</summary>
    /// <param name="widthPt">Width, pt.</param>
    /// <param name="heightPt">Height, pt.</param>
    /// <returns>The array text.</returns>
    private static string MediaBox(double widthPt, double heightPt) => string.Create(
        CultureInfo.InvariantCulture,
        $"/MediaBox[0 0 {widthPt} {heightPt}]");

    /// <summary>
    /// FS-07 §8's third item: the ordering sentence alone as the return value, cut before
    /// <c>xref written</c> so neither the xref clause nor the two qualification paragraphs after it
    /// can supply a word the sentence itself lost, and the whole item through
    /// <paramref name="item"/>.
    /// </summary>
    /// <param name="item">Receives the whole of item 3, its qualification paragraphs included.</param>
    /// <returns>The ordering sentence.</returns>
    private static string TraversalSentence(out string item)
    {
        string[] lines =
        [
            .. SpecFixtures.ReadRepositoryText(Fs07).Split('\n').Select(line => line.TrimEnd('\r')),
        ];

        int start = Array.FindIndex(lines, line => line.StartsWith(TraversalItem, StringComparison.Ordinal));
        Assert.True(start >= 0, $"{Fs07} no longer has a line beginning \"{TraversalItem}\"");

        int end = start + 1;
        while (end < lines.Length
            && !Regex.IsMatch(lines[end], @"^\d+\. ")
            && !lines[end].StartsWith("## ", StringComparison.Ordinal))
        {
            end++;
        }

        item = string.Join('\n', lines[start..end]);

        int xref = item.IndexOf("xref written", StringComparison.Ordinal);
        Assert.True(
            xref > 0,
            $"{Fs07}'s item 3 no longer continues \"xref written\", so the ordering sentence cannot "
            + "be cut from the clauses that follow it");

        return item[..xref];
    }
}
