using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §7's PDF/A-2b conformance checklist, one row at a time, over documents this emitter
/// produced.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every row of §7 has an acceptance column, and for eight of the ten it reads "veraPDF" and
/// nothing else.</b> That is the bar and it is met elsewhere — <c>tools/verapdf-gate</c> runs the
/// validator over every PdfA2b emission in CI, and its acceptance is zero failed rules. What this
/// class is for is the half a validator cannot give: a row that veraPDF passes today because
/// nothing in the fixture reached it reads exactly like a row that is implemented, and the
/// difference only shows up the day a fixture grows the content. So each row below asserts the
/// <em>emitter's</em> side of its requirement, in this repository's own terms, and says which
/// fixture reaches it.
/// </para>
/// <para>
/// <b>Row 5 is asserted here now, and the row it displaced said so first.</b> Until RE-691 no
/// fixture in this tree drew a missing glyph, so there was nothing in a produced document for this
/// class to look at, and the row pinned that <em>absence</em> — of the fixture, and of a gid-0
/// reference in any display list — precisely so it would redden the day one arrived.
/// <c>PDF/a2b-notdef-tofu</c> is that fixture, and
/// <see cref="Row_5_notdef_is_never_referenced_by_any_produced_PdfA2b_document"/> replaced the
/// absence with the rule: no produced PdfA2b page references <c>.notdef</c>, over every fixture
/// rather than over the new one. What the substitution draws instead — the outline, the pen, W7002,
/// and the <see cref="PdfProfile.Pdf17"/> control arm where gid 0 <em>is</em> shown — is
/// <c>NotdefTofuFixtureTests</c>', because those are claims about the emitter rather than about the
/// checklist.
/// </para>
/// <para>
/// <b>Rows 7 and 8 are absences, and an absence in one output is weak evidence.</b> §7 row 8's
/// implementation column is explicit — "emitter has no code paths for them" — so the assertion is
/// over the emitter's own surface as well as over a produced file:
/// <see cref="The_emitter_has_no_code_path_for_row_7_or_row_8_content"/> reads
/// <c>src/Rendlio.Render.Pdf</c> and <c>Rendlio.Ir</c> for the vocabulary, which is what makes the
/// claim about every document rather than about these six.
/// </para>
/// </remarks>
public sealed class Fs07PdfA2bChecklistTests
{
    /// <summary>The fixture every row that needs no fonts and no alpha is read over.</summary>
    private const string Fixture = SpecFixtures.A2bVeraPdf;

    /// <summary>The fixture whose document embeds a real FS-06 §11.6 subset — rows 4 and 6.</summary>
    private const string TextFixture = SpecFixtures.MinText;

    /// <summary>The fixture whose document paints translucently — row 9.</summary>
    private const string AlphaFixture = "PDF/alpha-extgstate";

    /// <summary>The fixtures, discovered exactly as the double-run gate discovers them.</summary>
    public static TheoryData<string> Fixtures
    {
        get
        {
            TheoryData<string> data = [];
            foreach (string fixture in PdfEmission.DiscoverFixtures())
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_1_the_pdfaid_identification_is_written_for_PdfA2b(string fixtureId)
    {
        // "always written for PdfA2b" — so this is over every fixture rather than over one, because
        // "always" is a claim about the emitter and not about a document. The two properties are
        // read out of the packet's own bytes; ISO 19005-2 §6.6.4 fixes both the namespace and the
        // two values, and PdfXmp holds each as one constant.
        string packet = Packet(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));

        Assert.Contains("xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"", packet, StringComparison.Ordinal);
        Assert.Contains("<pdfaid:part>2</pdfaid:part>", packet, StringComparison.Ordinal);
        Assert.Contains("<pdfaid:conformance>B</pdfaid:conformance>", packet, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_1_a_PDF_1_7_document_claims_no_conformance_it_was_not_validated_for(string fixtureId)
    {
        // The other half, and the one that stops row 1 passing by writing pdfaid unconditionally.
        // A Pdf17 document carrying `pdfaid:part 2` would be a statement in the file that a
        // validator was never asked to check — worse than an absent one, and invisible to a gate
        // that only ever looks at the PdfA2b emission.
        string packet = Packet(PdfEmission.Emit(fixtureId, PdfProfile.Pdf17));

        Assert.DoesNotContain("pdfaid", packet, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_2_DocInfo_and_XMP_agree_on_every_field_FS_07_9_names(string fixtureId)
    {
        // §7 row 2's acceptance: "DocInfo <-> XMP consistency (Title, Producer, Creator, dates) —
        // both generated from one PdfDocMeta". Read as a comparison of the two halves of the FILE,
        // not of the two writers' inputs: the writers share a record by construction, and what a
        // reader of the document sees is these bytes.
        DocumentIr document = PdfEmission.Input(fixtureId);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        var file = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));
        string packet = Packet(file);

        Assert.Equal(meta.Producer, PdfFile.LiteralString(file.Info.Body, "/Producer"));
        Assert.Equal(meta.Producer, Element(packet, "pdf:Producer"));

        Assert.Equal(meta.Creator, PdfFile.LiteralString(file.Info.Body, "/Creator"));
        Assert.Equal(meta.Creator, Element(packet, "xmp:CreatorTool"));

        Assert.Equal(PdfDates.Format(meta.CreationDate), PdfFile.LiteralString(file.Info.Body, "/CreationDate"));
        Assert.Equal(PdfDates.Format(meta.ModDate), PdfFile.LiteralString(file.Info.Body, "/ModDate"));
        Assert.Equal(PdfXmp.Instant(meta.CreationDate), Element(packet, "xmp:CreateDate"));
        Assert.Equal(PdfXmp.Instant(meta.ModDate), Element(packet, "xmp:ModifyDate"));

        // The Title row (FS-07 §9), whichever of its cases this fixture's IR is in. Of the seven
        // fixtures, four carry a null Title (a2b-verapdf, alpha-extgstate, clip-nesting,
        // deterministic-double-run) and three carry one (dash-strokes, metadata-xml-escape,
        // min-text) — so the theory reaches both arms without either being written down here as the
        // expected one, and the assertion is that DocInfo and the packet are in the SAME arm, which
        // is the failure §7 row 2 is about. The split is what makes the theory non-vacuous, so it is
        // stated; both halves are read off the inputs rather than transcribed from a prior run.
        if (meta.Title is null)
        {
            Assert.Null(DocInfoText(file.Info.Body, "/Title"));
            Assert.DoesNotContain("dc:title", packet, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(meta.Title, DocInfoText(file.Info.Body, "/Title"));
            Assert.Equal(meta.Title, Unescape(Element(packet, "rdf:li")));
        }
    }

    [Theory]
    [InlineData("Quarterly results")]
    [InlineData("Profit & Loss")]
    [InlineData("Q3 <draft> \"final\"")]
    [InlineData("Ünïcödé — a title with a dash")]
    public void Row_2_a_title_that_reaches_the_IR_reaches_both_halves_and_is_XML_escaped(string title)
    {
        // §9's first rule — IrMeta.Title verbatim — and §7 row 2 over it. The DocInfo copy is
        // PdfSharp's literal string and the packet copy is this front's XML text, so the two
        // spellings differ in the file and the VALUE has to be the same; anything else is row 2
        // broken by this front's own hand. `&`, `<` and `>` are escaped rather than refused, which
        // is RE-943's finding against PdfSharp's packet answered — it wrote them raw and left the
        // packet not well-formed XML.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document) with { Title = title };

        var file = new PdfFile(PdfEmission.Emit(document, meta, deterministic: true, PdfProfile.PdfA2b, SpecFixtures.PayloadsFor(document)));
        string packet = Packet(file);

        Assert.Equal(title, DocInfoText(file.Info.Body, "/Title"));
        Assert.Equal(title, Unescape(Element(packet, "rdf:li")));
        Assert.Contains("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">", packet, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_2_the_packet_is_well_formed_XML(string fixtureId)
    {
        // The claim the escaping exists for, checked by a parser rather than by inspection. The
        // reader is System.Xml, which shares no code with the StringBuilder that wrote the packet
        // — a writer checked by its own escaper agrees with itself. XmlReaderSettings here is a
        // TEST's reader over a string this test produced, so FS-12 §4's GuardedXml (which governs
        // engine code reading untrusted parts) is not what this is; the emitter reaches no XML API
        // at all, which is what keeps RENDLIO005 satisfied without an exemption.
        string packet = Packet(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));

        // The XMP header and trailer are processing instructions around the document; the packet as
        // a whole is a well-formed external parsed entity, which is what ISO 16684-1 §7.3.2
        // specifies and what a validator's XMP parser reads.
        XmlAssert.IsWellFormed(packet);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_3_the_catalog_names_exactly_one_output_intent_and_it_is_GTS_PDFA1(string fixtureId)
    {
        // The document half of row 3, which the child that landed PdfOutputIntent could assert only
        // over the type: "that a produced file's /OutputIntents array has exactly this one element
        // completes with the veraPDF sibling". This is that completion.
        var file = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));

        int[] intents = ArrayReferences(file.Catalog.Body, "/OutputIntents");
        PdfObject intent = file.Object(Assert.Single(intents));

        Assert.Equal("OutputIntent", intent.Type);
        Assert.Equal(PdfOutputIntent.Subtype, PdfFontObjects.NameValue(intent, "/S"));
        Assert.Equal(PdfOutputIntent.ConditionIdentifier, PdfFile.LiteralString(intent.Body, "/OutputConditionIdentifier"));

        // ISO 19005-2 admits a single output intent and veraPDF fails a second, so the array's
        // length is the assertion — and the object it names is a real one, with the bundled
        // profile's own bytes behind it. Inflated with the platform decoder, which shares no code
        // with FS-07 §8.4's encoder that wrote the stream.
        PdfObject destination = PdfFontObjects.Referenced(file, intent, "/DestOutputProfile");

        Assert.Equal(BundledIccProfile.Bytes.ToArray(), PdfFontObjects.Inflated(file, destination));
        Assert.Equal(BundledIccProfile.Header.ComponentCount, PdfFontObjects.Integer(destination, "/N"));
        Assert.Equal(BundledIccProfile.Header.AlternateColourSpace, PdfFontObjects.NameValue(destination, "/Alternate"));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_3_the_output_intent_is_written_in_both_profiles(string fixtureId)
    {
        // FS-07 §5 and §7 row 3 both say "both profiles", and the natural misreading — gate it on
        // PdfA2b because §7 is the PDF/A-2b checklist — would leave every Pdf17 document's colour
        // meaning unstated. Asserted on the produced file, because the type-level version of this
        // claim (A2bVeraPdfFixtureTests) passes over an emitter that never placed the objects.
        var pdf17 = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.Pdf17));
        var pdfA2b = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));

        PdfObject inPdf17 = pdf17.Object(Assert.Single(ArrayReferences(pdf17.Catalog.Body, "/OutputIntents")));
        PdfObject inPdfA2b = pdfA2b.Object(Assert.Single(ArrayReferences(pdfA2b.Catalog.Body, "/OutputIntents")));

        Assert.Equal(inPdf17.Body, inPdfA2b.Body);
        Assert.Equal(
            PdfFontObjects.Inflated(pdf17, PdfFontObjects.Referenced(pdf17, inPdf17, "/DestOutputProfile")),
            PdfFontObjects.Inflated(pdfA2b, PdfFontObjects.Referenced(pdfA2b, inPdfA2b, "/DestOutputProfile")));
    }

    [Theory]
    [InlineData(PdfProfile.Pdf17)]
    [InlineData(PdfProfile.PdfA2b)]
    public void Row_4_every_font_is_embedded_and_subset_in_both_profiles(PdfProfile profile)
    {
        // "always, both profiles (FS-06 §11)" — so the theory arms are the profiles and the
        // assertion is that the font program is IN the file rather than referenced by name. The
        // subset half is the tag: FS-06 §11.5 makes an embedded font's name TAG+Family, six upper
        // -case letters and a plus, and a full face carries no such prefix.
        var file = new PdfFile(PdfEmission.Emit(TextFixture, profile));
        PdfObject type0 = PdfFontObjects.Type0(file);
        PdfObject descendant = PdfFontObjects.Descendant(file, type0);
        PdfObject descriptor = PdfFontObjects.Referenced(file, descendant, "/FontDescriptor");
        PdfObject program = PdfFontObjects.Referenced(file, descriptor, "/FontFile2");

        Assert.True(program.HasStream, "the /FontFile2 object carries no stream");
        Assert.Equal(MinTextFixture.Shared.Payloads[0].SubsetBytes.ToArray(), PdfFontObjects.Inflated(file, program));

        // Never a /FontFile or /FontFile3: ISO 19005-2 §6.2.11.4 admits one font program per
        // descriptor, and a second key would be a second program for the same face.
        Assert.DoesNotContain("/FontFile3", descriptor.Body, StringComparison.Ordinal);

        string baseFont = PdfFontObjects.NameValue(type0, "/BaseFont");
        Assert.Matches("^[A-Z]{6}\\+", baseFont);
        Assert.Equal(baseFont, PdfFontObjects.NameValue(descendant, "/BaseFont"));
        Assert.Equal(baseFont, PdfFontObjects.NameValue(descriptor, "/FontName"));
    }

    [Theory]
    [InlineData(PdfProfile.Pdf17)]
    [InlineData(PdfProfile.PdfA2b)]
    public void Row_6_the_CIDSet_is_present_and_lists_every_CID_the_program_defines(PdfProfile profile)
    {
        // "CIDSet present and correct for subset CIDFonts", and correct is ISO 19005-2 §6.2.11.4.2:
        // it identifies "all CIDs which are present in the font program, regardless of whether a CID
        // in the font is referenced or used by the PDF or not". §4 writes /CIDToGIDMap /Identity, so
        // a CID is a gid; FS-06 §11.3's subset keeps the face's original ids and empties the glyf
        // record of a dropped glyph rather than removing the slot; so the CIDs present are the whole
        // of maxp.numGlyphs — 2 783 for this fixture's Carlito subset, of which 20 are drawn.
        //
        // The implementation column used to read "generated from used-gid set", and that is what
        // wiring §7's own acceptance instrument found: veraPDF 1.30.2 failed PDF/min-text on this
        // clause and on nothing else in the whole PdfA2b fixture set (RE-690). The row's own
        // measurement is now in tools/verapdf-gate; this is the same claim without the validator.
        var file = new PdfFile(PdfEmission.Emit(TextFixture, profile));
        PdfObject descendant = PdfFontObjects.Descendant(file, PdfFontObjects.Type0(file));
        PdfObject descriptor = PdfFontObjects.Referenced(file, descendant, "/FontDescriptor");
        byte[] cidSet = PdfFontObjects.Inflated(file, PdfFontObjects.Referenced(file, descriptor, "/CIDSet"));

        ushort glyphCount = MinTextFixture.Shared.Payloads[0].GlyphCount;
        Assert.Equal((glyphCount + 7) / 8, cidSet.Length);

        for (int bit = 0; bit < cidSet.Length * 8; bit++)
        {
            bool set = (cidSet[bit / 8] & (0x80 >> (bit % 8))) != 0;
            Assert.Equal(bit < glyphCount, set);
        }

        // And every drawn glyph is inside it, which is what the clause is ultimately for — asserted
        // separately so a glyph count that had drifted below the retained set would fail here as
        // well as at the handoff's own check.
        Assert.All(
            MinTextFixture.Shared.Payloads[0].UsedGids,
            gid => Assert.True(gid < glyphCount, $"gid {gid} is outside the program's {glyphCount} glyphs"));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_7_no_produced_document_is_encrypted(string fixtureId)
    {
        // ISO 32000-1 §7.5.5: an encrypted document is one whose trailer carries /Encrypt, and its
        // /ID entries then have a second job. The absence in the trailer is the whole of what a
        // reader checks; the absence of a code path is the row's implementation column and is the
        // test below.
        var file = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));

        Assert.DoesNotContain("/Encrypt", file.Trailer, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_8_no_produced_document_carries_an_action_an_annotation_or_an_embedded_file(string fixtureId)
    {
        // The output half of row 8. Every key here is the one ISO 32000-1 gives the feature: /JS
        // and /JavaScript (§12.6.4.16), /Launch (§12.6.4.5), /EmbeddedFiles and /Filespec
        // (§7.11.4), /Annots and /Annot (§12.5), /AcroForm (§12.7.2), and /OpenAction and /AA
        // (§12.6.4.1) because an action reaches a document through them without any of the words
        // above appearing.
        //
        // Scanned in the DICTIONARIES, and that placement is the point: each of these keys is a
        // dictionary entry, so the structure is where its presence would mean anything, and the
        // structure is the one region of the file whose bytes are not arbitrary. A sweep of the raw
        // file also reads every Flate-compressed stream, where a two- or three-byte needle like /AA
        // is arithmetic rather than evidence — PdfObject.Dictionary's remarks carry the numbers.
        var file = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));

        foreach (string forbidden in ForbiddenKeys)
        {
            // The trailer is a dictionary the object list does not contain, and /Encrypt lives
            // there (row 7 checks it in its own right; this keeps row 8's sweep whole).
            Assert.DoesNotContain(forbidden, file.Trailer, StringComparison.Ordinal);

            foreach (PdfObject candidate in file.Objects)
            {
                Assert.DoesNotContain(forbidden, candidate.Dictionary, StringComparison.Ordinal);
            }
        }

        // ...and the raw file too, for the needles long enough that a chance spelling inside a
        // compressed stream is not a realistic outcome. This is the half that would catch a key in
        // a region the reader above does not model at all — an object the xref does not list, or
        // bytes between objects — so it is kept rather than replaced, at the length where it costs
        // nothing.
        string text = Encoding.Latin1.GetString(file.Bytes);

        foreach (string forbidden in ForbiddenKeys)
        {
            if (forbidden.Length >= BinarySafeNeedleLength)
            {
                Assert.DoesNotContain(forbidden, text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void The_emitter_has_no_code_path_for_row_7_or_row_8_content()
    {
        // Row 8's implementation column is "emitter has no code paths for them", and row 7's is
        // "never at M1". An assertion over six produced documents cannot say that — it says those
        // six documents have none, over inputs that could not have asked for one. This says it
        // about the emitter: the vocabulary appears nowhere in the assembly that writes PDFs, so
        // there is no branch any input could take to reach it.
        //
        // Comments are stripped first, because this file and the emitter's own remarks discuss the
        // forbidden keys by name — a scan over raw text would find the prose that explains why the
        // code is absent and call it the code.
        foreach (string path in Directory.EnumerateFiles(
            SpecFixtures.ResolveRepositoryPath("src/Rendlio.Render.Pdf"),
            "*.cs",
            SearchOption.AllDirectories))
        {
            string code = CSharpComments.Strip(File.ReadAllText(path));

            foreach (string forbidden in ForbiddenKeys)
            {
                Assert.DoesNotContain(
                    '"' + forbidden,
                    code,
                    StringComparison.Ordinal);
            }

            // The PdfSharp members that would create one without naming the key. Each is a public
            // API on a type this assembly already uses, so "we never call it" is a fact worth
            // pinning rather than one worth assuming.
            foreach (string member in PdfSharpEntryPoints)
            {
                Assert.DoesNotContain(member, code, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Row_8_the_IR_cannot_carry_any_of_it_either()
    {
        // G1 criterion 2 requires an occurrence of an OUT feature to produce a features[] entry
        // with status unsupported/skipped and count >= 1, and no such entry is emitted for
        // F-PDF-encryption or F-PDF-annotations. The reason is this, and it is asserted rather than
        // stated in prose: FS-08 §3.1's op set is frozen at nine, IrOp's hierarchy is closed over
        // them, and not one is an annotation, an action, an attachment or a form field — so there
        // is no input to the emitter that could raise the occurrence. An entry with count 0 would
        // be the report claiming a document was inspected for something the pipeline cannot
        // represent.
        Type[] ops =
        [
            .. typeof(IrOp).Assembly.GetTypes()
                .Where(candidate => candidate.IsSubclassOf(typeof(IrOp)) && !candidate.IsAbstract)
                .OrderBy(candidate => candidate.Name, StringComparer.Ordinal),
        ];

        Assert.Equal(9, ops.Length);

        foreach (Type op in ops)
        {
            foreach (string forbidden in ForbiddenIrConcepts)
            {
                Assert.DoesNotContain(forbidden, op.Name, StringComparison.OrdinalIgnoreCase);
            }
        }

        // And the nine are the nine FS-08 §3.1 names, so a tenth op added under a harmless name
        // fails the count above rather than passing the name check.
        Assert.Equal(
            9,
            typeof(IrOpNames).GetFields()
                .Count(field => field.IsLiteral && field.FieldType == typeof(string)));
    }

    [Fact]
    public void Row_9_transparency_is_a_shared_ExtGState_carrying_ca_and_CA_and_nothing_else()
    {
        // "Transparency restricted to Normal blend + ca/CA + image SMask". The image half is
        // F-PDF-images' (FS-07 OPEN-7) and no document reaches it. What a produced document does
        // carry is §5's ExtGStates, and the restriction is that each is exactly the two alpha
        // entries: a /BM would be a blend mode, and any value of it other than /Normal is what this
        // row forbids. Absence is the stronger form — /Normal is the default (ISO 32000-1 table
        // 58), so a document that never writes /BM cannot write a non-Normal one.
        var file = new PdfFile(PdfEmission.Emit(AlphaFixture, PdfProfile.PdfA2b));
        PdfObject[] states =
        [
            .. file.Objects.Where(candidate =>
                candidate.Body.Contains("/ca", StringComparison.Ordinal)
                && candidate.Body.Contains("/CA", StringComparison.Ordinal)),
        ];

        Assert.NotEmpty(states);
        foreach (PdfObject state in states)
        {
            Assert.DoesNotContain("/BM", state.Dictionary, StringComparison.Ordinal);
            Assert.DoesNotContain("/SMask", state.Dictionary, StringComparison.Ordinal);
        }

        // And in no other dictionary either: a blend mode set on a page group or an XObject would be
        // outside these objects entirely. Over the dictionaries rather than over the raw file for
        // the reason PdfObject.Dictionary's remarks give — /BM is two bytes after the slash, and a
        // compressed stream that happened to spell it would red a CONFORMANCE row for a reason that
        // is not about conformance. Neither /BM nor /SMask clears BinarySafeNeedleLength, so neither
        // gets a raw-file sweep beside it.
        foreach (PdfObject candidate in file.Objects)
        {
            Assert.DoesNotContain("/BM", candidate.Dictionary, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("/BM", file.Trailer, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Row_10_the_conformance_profile_changes_no_operator_except_row_5s_substitution(string fixtureId)
    {
        // "operators generated from the §4 table only". The table check itself is
        // ContentStreamSyntaxTests — a closed operator table, an arity per operator and ISO 32000-1
        // §7.3.3's number form — and it reads every produced document's page streams through
        // PdfA2bPageStreams below, so row 10's claim is over the documents veraPDF validates rather
        // than over the writer in isolation.
        //
        // What this row adds is the reason the two are one claim: a document's operators do not
        // depend on its conformance profile. Without it, a §7 checklist could be satisfied by a
        // PdfA2b branch that wrote a narrower operator set than the goldens pin, and every §4
        // assertion in this assembly would still be about the other profile's bytes.
        //
        // **Row 5 is the one exception and it is a stated one** (RE-691). ISO 19005-2 §6.2.11.8
        // forbids a PdfA2b document from referencing `.notdef`, so a page that draws a missing glyph
        // shows it under Pdf17 and draws its outline under PdfA2b — the profile changing operators
        // is the requirement rather than a violation of this row. The exception is keyed off the
        // display list, not off the fixture's name, so it applies to exactly the pages that need it
        // and a profile branch anywhere else still reddens here.
        var pdf17 = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.Pdf17));
        var pdfA2b = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));

        string[] under17 = [.. PageStreams(pdf17)];
        string[] underA2b = [.. PageStreams(pdfA2b)];

        Assert.NotEmpty(under17);

        if (!DrawsAMissingGlyph(fixtureId))
        {
            Assert.Equal(under17, underA2b);
            return;
        }

        // The exception, asserted rather than merely excused: the two differ, and they differ in the
        // direction row 5 states. What the difference IS — the outline, the pen, the count — is
        // NotdefTofuFixtureTests', and every operator of the PdfA2b stream is still one §4's table
        // declares, which ContentStreamSyntaxTests reads off PdfA2bPageStreams below.
        Assert.NotEqual(under17, underA2b);
        Assert.Contains(under17, stream => PdfStreams.GlyphCodes(stream).Contains("0000", StringComparer.Ordinal));
        Assert.DoesNotContain(underA2b, stream => PdfStreams.GlyphCodes(stream).Contains("0000", StringComparer.Ordinal));
    }

    /// <summary>
    /// Whether a fixture's display list draws gid 0 — the condition FS-07 §7 row 5 turns on, read
    /// off the input rather than off the fixture's name.
    /// </summary>
    /// <param name="fixtureId">The fixture id.</param>
    /// <returns><see langword="true"/> when at least one glyph of at least one run is gid 0.</returns>
    private static bool DrawsAMissingGlyph(string fixtureId) =>
        PdfEmission.Input(fixtureId).Pages
            .SelectMany(static page => page.Ops.OfType<IrTextOp>())
            .SelectMany(static run => run.Glyphs)
            .Any(static glyph => glyph.Gid == 0);

    /// <summary>
    /// Every page content stream of the <see cref="PdfProfile.PdfA2b"/> emission of every fixture,
    /// named — what <c>ContentStreamSyntaxTests</c> puts through FS-07 §4's operator table.
    /// </summary>
    /// <returns>One entry per page: a name for the failure message, and the operator text.</returns>
    internal static IEnumerable<(string Name, string Text)> PdfA2bPageStreams()
    {
        foreach (string fixtureId in PdfEmission.DiscoverFixtures())
        {
            var file = new PdfFile(PdfEmission.Emit(fixtureId, PdfProfile.PdfA2b));
            int page = 0;

            foreach (string stream in PageStreams(file))
            {
                page++;
                yield return (
                    $"PdfA2b {fixtureId} page {page.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                    stream);
            }
        }
    }

    /// <summary>Every page's content stream, inflated, in page order.</summary>
    /// <param name="file">The produced document.</param>
    /// <returns>The operator text of each page.</returns>
    private static IEnumerable<string> PageStreams(PdfFile file)
    {
        foreach (PdfObject page in file.Objects.Where(candidate => candidate.Type == "Page"))
        {
            PdfObject content = PdfFontObjects.Referenced(file, page, "/Contents");
            yield return PdfStreams.InflateToText(PdfStreams.StreamBytes(file, content));
        }
    }

    [Fact]
    public void The_artefact_directory_holds_the_PdfA2b_document_veraPDF_validates_for_every_fixture()
    {
        // FS-07 §7's acceptance row — "veraPDF (approved, CI only) runs on every PdfA2b fixture …
        // zero failed rules" — needs documents on disk for a validator that is not a NuGet package
        // and is never called from engine code (RENDLIO001). This is where they come from:
        // tools/verapdf-gate reads this directory, and build.yml runs the gate and uploads its
        // report. A step that validated an empty directory would be a green row with no evidence
        // behind it, so the set of files is asserted here rather than assumed there.
        //
        // Cleared before the sweep for the reason Fs07DoubleRunGateTests gives: nothing else clears
        // artifacts/, so a renamed fixture would leave a document behind and the gate would keep
        // validating a file no fixture produces.
        string directory = PdfEmission.ClearArtifacts(PdfEmission.PdfA2bArtifacts);
        IReadOnlyList<string> fixtures = PdfEmission.DiscoverFixtures();

        foreach (string fixture in fixtures)
        {
            string path = PdfEmission.WriteArtifact(
                PdfEmission.PdfA2bArtifacts,
                fixture,
                PdfEmission.Emit(fixture, PdfProfile.PdfA2b));

            Assert.True(File.Exists(path), path + " was not written");
            Assert.True(new FileInfo(path).Length > 0, path + " is empty");
        }

        string[] expected =
        [
            .. fixtures
                .Select(fixture => fixture.Replace('/', '-') + ".pdf")
                .OrderBy(name => name, StringComparer.Ordinal),
        ];
        string[] present =
        [
            .. Directory.GetFiles(directory, "*.pdf")
                .Select(path => new FileInfo(path).Name)
                .OrderBy(name => name, StringComparer.Ordinal),
        ];

        Assert.Equal(expected, present);
    }

    [Fact]
    public void Row_5_notdef_is_never_referenced_by_any_produced_PdfA2b_document()
    {
        // FS-07 §7 row 5, and the row this class used to record as unreached: until RE-691 no
        // fixture drew a missing glyph, so the rule had nothing to look at and the absence was
        // asserted instead. `PDF/a2b-notdef-tofu` reaches it now, and the claim is stated the way
        // ISO 19005-2 §6.2.11.8 states it — over every produced PdfA2b document rather than over
        // the one fixture, so the day another fixture draws a tofu it is covered by existing.
        //
        // Read off the produced documents rather than off the retained gid sets: a subset RETAINS
        // gid 0 (FS-06 §11.3 keeps the face's own ids and `.notdef` is id 0 in every sfnt), and row
        // 5 is about a gid 0 being REFERENCED by a text run, which is a different set entirely.
        Assert.Contains(NotdefTofuFixture.Id, PdfEmission.DiscoverFixtures());

        foreach ((string name, string stream) in PdfA2bPageStreams())
        {
            // Code by code, because the claim above is over EVERY produced document and a substring
            // cannot make it. `<0000` only matches a gid 0 at a glyph string's head, so
            // `<00410000>` — an `A` then a `.notdef` — reads as clean; and the shorter `0000`
            // matches FS-07 §4's own `0.0000 0.0000 0.0000 rg`, so it fires on a page with no
            // glyphs at all. PdfStreams.GlyphCodes parses the `<…>` strings of each `Tj`/`TJ`,
            // which is what makes this ISO 19005-2 §6.2.11.8's claim rather than a needle's.
            Assert.False(
                PdfStreams.GlyphCodes(stream).Contains("0000", StringComparer.Ordinal),
                name + " references .notdef, which ISO 19005-2 §6.2.11.8 forbids of a PDF/A-2b file");
        }

        // And the fixture really does put the rule under load: its display list draws gid 0, so the
        // sweep above is a statement about a document that had a `.notdef` to reference and did not
        // — not about a corpus that never had one. What the substitution draws instead, and that
        // Pdf17 still shows the glyph, are NotdefTofuFixtureTests'.
        Assert.True(
            DrawsAMissingGlyph(NotdefTofuFixture.Id),
            NotdefTofuFixture.Id + " no longer draws a glyph a font cannot cover, so row 5 is unreached again");
    }

    /// <summary>
    /// The shortest needle this class will look for in the <b>raw</b> file rather than only in its
    /// dictionaries.
    /// </summary>
    /// <remarks>
    /// A produced document is a few kilobytes of Flate output around its dictionaries, and over that
    /// much data a given three-byte sequence appears about once in four thousand documents — so
    /// <c>/JS</c>, <c>/AA</c> and <c>/BM</c> swept over the raw file are a latent trap that reddens
    /// a conformance row for a reason that has nothing to do with conformance, deterministically,
    /// on whichever future fixture happens to compress that way. At seven bytes the same estimate is
    /// about one in 10^13 and the sweep costs nothing. The short keys are asserted in the
    /// dictionaries instead, which is where a PDF key means anything at all —
    /// <see cref="PdfObject.Dictionary"/> carries the argument.
    /// </remarks>
    private const int BinarySafeNeedleLength = 7;

    /// <summary>
    /// The ISO 32000-1 keys FS-07 §7 rows 7 and 8 forbid, each with its leading slash so a
    /// substring match cannot be satisfied by ordinary prose.
    /// </summary>
    /// <remarks>
    /// <c>/Filter</c> is deliberately absent although <c>/Filespec</c> shares its prefix: every
    /// stream this front writes carries <c>/Filter /FlateDecode</c>, so the key has to be spelled
    /// in full to distinguish the file specification from the compression filter.
    /// </remarks>
    private static readonly string[] ForbiddenKeys =
    [
        "/JS",
        "/JavaScript",
        "/Launch",
        "/EmbeddedFiles",
        "/Filespec",
        "/Annots",
        "/AcroForm",
        "/OpenAction",
        "/AA",
        "/Encrypt",
    ];

    /// <summary>
    /// The PdfSharp members that would put row 7 or row 8 content into a document without the key
    /// appearing in this repository's own source.
    /// </summary>
    private static readonly string[] PdfSharpEntryPoints =
    [
        "SecuritySettings",
        "PdfSecurityHandler",
        "AcroForm",
        "Annotations",
        "PdfAnnotation",
        "PdfOutline",
    ];

    /// <summary>
    /// The words an IR op would have to carry to be one of the things FS-07 §7 rows 7 and 8 forbid.
    /// </summary>
    private static readonly string[] ForbiddenIrConcepts =
    [
        "Annot",
        "Action",
        "JavaScript",
        "Launch",
        "Embedded",
        "Widget",
        "Form",
        "Encrypt",
    ];

    /// <summary>The XMP packet of one produced document, as text.</summary>
    /// <param name="pdf">The document.</param>
    /// <returns>The packet.</returns>
    private static string Packet(byte[] pdf) => Packet(new PdfFile(pdf));

    /// <summary>The XMP packet of one produced document, as text.</summary>
    /// <param name="file">The document.</param>
    /// <returns>The packet.</returns>
    private static string Packet(PdfFile file)
    {
        PdfObject metadata = Assert.IsType<PdfObject>(file.XmpMetadata);

        // Read as UTF-8, which is what ISO 16684-1 §7.3.2 makes the packet's encoding and what the
        // emitter writes; the stream is unfiltered, so the bytes between `stream` and `endstream`
        // are the packet.
        return Encoding.UTF8.GetString(PdfStreams.StreamBytes(file, metadata));
    }

    /// <summary>
    /// One DocInfo text-string entry, decoded from whichever of ISO 32000-1 §7.9.2.2's two
    /// spellings PdfSharp used for it.
    /// </summary>
    /// <param name="body">The DocInfo object's body.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The decoded text, or <see langword="null"/> when the key is absent.</returns>
    /// <remarks>
    /// <b>FS-07 §7 row 2 is about the value, not about the spelling.</b> A PDF text string is either
    /// PDFDocEncoded in a literal string or UTF-16BE behind a <c>FE FF</c> byte-order mark, and
    /// PdfSharp picks per value: <c>Quarterly results</c> comes out as <c>(Quarterly results)</c>
    /// and a title with an umlaut in it comes out as a hexadecimal string. The XMP packet has one
    /// spelling for both (UTF-8 XML text), so a comparison that only knew the literal form would
    /// report row 2 broken on exactly the titles where the two halves are hardest to keep together.
    /// </remarks>
    private static string? DocInfoText(string body, string key)
    {
        if (PdfFile.LiteralString(body, key) is string literal)
        {
            return literal;
        }

        // White space inside the digits, because ISO 32000-1 §7.3.4.3 admits it and PdfSharp uses
        // it: a long value comes out wrapped, with a line break in the middle of the hex.
        Match hex = Regex.Match(body, Regex.Escape(key) + @"\s*<([0-9A-Fa-f\s]*)>", RegexOptions.None);
        if (!hex.Success)
        {
            return null;
        }

        byte[] bytes = Convert.FromHexString(
            Regex.Replace(hex.Groups[1].Value, @"\s", string.Empty, RegexOptions.None));

        Assert.True(
            bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF,
            $"{key} is a hexadecimal string without ISO 32000-1 §7.9.2.2's UTF-16BE byte-order mark");

        return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
    }

    /// <summary>The text content of the first occurrence of one element.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="element">The element name, e.g. <c>pdf:Producer</c>.</param>
    /// <returns>The text, still XML-escaped.</returns>
    private static string Element(string packet, string element)
    {
        Match match = Regex.Match(
            packet,
            "<" + Regex.Escape(element) + "[^>]*>(.*?)</" + Regex.Escape(element) + ">",
            RegexOptions.Singleline);

        Assert.True(match.Success, $"the packet carries no <{element}> element:\n{packet}");
        return match.Groups[1].Value;
    }

    /// <summary>Reverses <c>PdfXmp</c>'s three escapes, so a round trip can be asserted.</summary>
    /// <param name="escaped">The escaped text.</param>
    /// <returns>The original.</returns>
    private static string Unescape(string escaped) => escaped
        .Replace("&lt;", "<", StringComparison.Ordinal)
        .Replace("&gt;", ">", StringComparison.Ordinal)
        .Replace("&amp;", "&", StringComparison.Ordinal);

    /// <summary>The object numbers an array-valued key of one dictionary references.</summary>
    /// <param name="body">The dictionary text.</param>
    /// <param name="key">The key, with its leading slash.</param>
    /// <returns>The numbers, in array order.</returns>
    private static int[] ArrayReferences(string body, string key)
    {
        Match array = Regex.Match(body, Regex.Escape(key) + @"\s*\[([^\]]*)\]", RegexOptions.Singleline);
        Assert.True(array.Success, $"no array under {key} in: {body}");

        return
        [
            .. Regex.Matches(array.Groups[1].Value, @"(\d+)\s+\d+\s+R")
                .Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)),
        ];
    }
}
