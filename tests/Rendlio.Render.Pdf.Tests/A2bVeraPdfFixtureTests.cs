using System.IO.Compression;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/a2b-verapdf</c>, as far as the FS-07 §7 row 3 child can take it: the
/// output intent is written, its subtype is <c>GTS_PDFA1</c>, there is one of it, and its
/// <c>/DestOutputProfile</c> stream carries the bundled profile's bytes — in <b>both</b> profiles.
/// </summary>
/// <remarks>
/// <para>
/// Rows 1, 2 and 4–10 of FS-07 §7 are not asserted here and the fixture's README says which
/// sibling owns each. This class is deliberately not named for the whole fixture's acceptance bar:
/// veraPDF is not run by anything in this repository yet, so nothing below is evidence that a
/// produced document passes it — the strongest claim here is that the two objects a produced
/// document will carry are the ones §7 row 3 describes.
/// </para>
/// <para>
/// <b>The load-bearing test is <see cref="Both_profiles_get_the_same_single_output_intent"/>.</b>
/// FS-07 §5 and §7 row 3 each say the sRGB output intent is present in both profiles, and the
/// natural misreading — §7 is the PDF/A-2b checklist, so gate it on <see cref="PdfProfile.PdfA2b"/>
/// — produces a <c>Pdf17</c> document whose colour meaning nothing states. Every other assertion
/// in this file would still pass under that misreading.
/// </para>
/// </remarks>
public sealed class A2bVeraPdfFixtureTests
{
    /// <summary>
    /// The object number the goldens were written with. FS-07 §8.3 fixes the traversal — catalog,
    /// XMP metadata, then "OutputIntent + ICC stream" — so with the packet at object 2 the pair
    /// lands at 3 and 4 and the ICC stream is the second of them. It is the *caller's* number, not
    /// a claim this front makes: <see cref="The_dictionary_references_the_object_number_it_is_given"/>
    /// is what keeps it a parameter, and a change to §8.3's order moves this constant and the
    /// golden together and touches nothing else.
    /// </summary>
    private const int DestOutputProfileObject = 4;

    [Fact]
    public void Both_profiles_get_the_same_single_output_intent()
    {
        var pdf17 = PdfOutputIntent.ForProfile(PdfProfile.Pdf17);
        var pdfA2b = PdfOutputIntent.ForProfile(PdfProfile.PdfA2b);

        // One object, so a document written for either profile cannot end up with two different
        // output intents, and there is no per-profile branch for one of them to take.
        Assert.Same(pdf17, pdfA2b);

        // And every product of it is byte-identical, which is the form the claim takes in the
        // emitted file. Asserted through the members rather than inferred from Assert.Same, because
        // an implementation that returned one instance and then branched on the profile inside a
        // member would satisfy the reference check alone.
        Assert.Equal(pdf17.ProfileBytes.ToArray(), pdfA2b.ProfileBytes.ToArray());
        Assert.Equal(pdf17.ComponentCount, pdfA2b.ComponentCount);
        Assert.Equal(pdf17.AlternateColourSpace, pdfA2b.AlternateColourSpace);
        byte[] encoded = pdf17.CompressProfile(PinnedFlate.Instance);

        Assert.Equal(encoded, pdfA2b.CompressProfile(PinnedFlate.Instance));
        Assert.Equal(
            pdf17.DestOutputProfileDictionary(encoded),
            pdfA2b.DestOutputProfileDictionary(encoded));
    }

    [Fact]
    public void A_profile_FS_07_states_no_rule_for_is_refused()
    {
        // FS-07 §5 and §7 row 3 name two profiles. A third PdfProfile member must not inherit this
        // decision by compiling: without this, adding one would silently emit the sRGB output
        // intent into a conformance profile nobody had read §5 against.
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfOutputIntent.ForProfile((PdfProfile)7));
    }

    [Fact]
    public void The_golden_is_the_output_intent_dictionary()
    {
        Assert.Equal(
            Golden(SpecFixtures.A2bVeraPdfOutputIntentGolden),
            PdfOutputIntent.OutputIntentDictionary(DestOutputProfileObject));
    }

    [Fact]
    public void The_golden_is_the_dest_output_profile_stream_dictionary()
    {
        var intent = PdfOutputIntent.ForProfile(PdfProfile.PdfA2b);

        // /Length is the length of the *encoded* data, so it comes from the compressor's output
        // rather than being restated — a golden that spelled the profile's own 736 would describe
        // a stream no reader could parse past.
        Assert.Equal(
            Golden(SpecFixtures.A2bVeraPdfDestOutputProfileGolden),
            intent.DestOutputProfileDictionary(intent.CompressProfile(PinnedFlate.Instance)));
    }

    [Fact]
    public void The_output_intent_subtype_is_GTS_PDFA1()
    {
        // ISO 19005-2 kept PDF/A-1's key rather than minting a GTS_PDFA2, so this is the one
        // spelling a validator looks for. Read off the golden as well as the constant: the constant
        // alone would agree with an emitter that never wrote it.
        Assert.Equal("GTS_PDFA1", PdfOutputIntent.Subtype);
        Assert.Contains("/S /GTS_PDFA1", Golden(SpecFixtures.A2bVeraPdfOutputIntentGolden), StringComparison.Ordinal);
    }

    [Fact]
    public void The_golden_carries_exactly_one_output_intent()
    {
        // FS-07 §7 row 3 says "single OutputIntent" and a second is a veraPDF failure. What is
        // checkable without a document assembler is that the array element this front produces is
        // one dictionary — one /Type, one /S, one /DestOutputProfile. That a produced file's
        // /OutputIntents array has exactly this one element completes with the veraPDF sibling; the
        // fixture README states so rather than letting this test read as the whole claim.
        string golden = Golden(SpecFixtures.A2bVeraPdfOutputIntentGolden);

        Assert.Equal(1, Occurrences(golden, "/Type /OutputIntent"));
        Assert.Equal(1, Occurrences(golden, "/S /"));
        Assert.Equal(1, Occurrences(golden, "/DestOutputProfile "));
        Assert.Equal(2, PdfOutputIntent.ObjectCount);
    }

    [Fact]
    public void The_stream_data_inflates_to_the_bundled_profile_byte_for_byte()
    {
        // The claim FS-07 §7 row 3 makes about the stream: it is the bundled profile, not a
        // re-encoding of it. Checked against the file committed under src/ rather than against
        // BundledIccProfile.Bytes, so a compressor that round-tripped its own input would not
        // satisfy it.
        byte[] compressed = PdfOutputIntent.ForProfile(PdfProfile.Pdf17).CompressProfile(PinnedFlate.Instance);

        Assert.Equal(SpecFixtures.ReadRepositoryBytes(SpecFixtures.BundledIccProfilePath), Inflate(compressed));
    }

    [Fact]
    public void The_stream_dictionary_states_N_and_Alternate_from_the_profile()
    {
        // The bundled profile is RGB, so 3 and /DeviceRGB are also what a hardcoded pair would
        // produce. IccProfileHeaderTests is what tells the two apart, over the greyscale and CMYK
        // headers this tree has no asset for; this asserts the wiring reaches them.
        var intent = PdfOutputIntent.ForProfile(PdfProfile.PdfA2b);

        Assert.Equal(BundledIccProfile.Header.ComponentCount, intent.ComponentCount);
        Assert.Equal(BundledIccProfile.Header.AlternateColourSpace, intent.AlternateColourSpace);
        Assert.Equal(
            "<< /N 3 /Alternate /DeviceRGB /Filter /FlateDecode /Length 611 >>",
            intent.DestOutputProfileDictionary(intent.CompressProfile(PinnedFlate.Instance)));

        // And 611 is the *encoded* length, not the profile's — the two are different numbers here,
        // which is what makes the distinction assertable at all.
        Assert.Equal(736, intent.ProfileBytes.Length);
        Assert.Equal(611, intent.CompressProfile(PinnedFlate.Instance).Length);
    }

    [Fact]
    public void The_dictionary_references_the_object_number_it_is_given()
    {
        // The golden pins one number; this pins that it is a parameter. An implementation with
        // FS-07 §8.3's 4 baked in would match the golden exactly and break the first time the
        // metadata sibling changed how many objects precede the pair.
        Assert.Contains(" /DestOutputProfile 9 0 R ", PdfOutputIntent.OutputIntentDictionary(9), StringComparison.Ordinal);
        Assert.Contains(" /DestOutputProfile 1234 0 R ", PdfOutputIntent.OutputIntentDictionary(1234), StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfOutputIntent.OutputIntentDictionary(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfOutputIntent.OutputIntentDictionary(-1));
    }

    [Fact]
    public void The_condition_identifier_needs_no_PDF_string_escaping()
    {
        // The premise behind writing `(sRGB IEC61966-2.1)` with no escaper: a PDF literal string
        // must escape `(`, `)` and `\`, and this constant contains none of them. If the value ever
        // changes to one that does, this fails rather than the file becoming unparseable.
        Assert.Equal("sRGB IEC61966-2.1", PdfOutputIntent.ConditionIdentifier);
        Assert.DoesNotContain('(', PdfOutputIntent.ConditionIdentifier);
        Assert.DoesNotContain(')', PdfOutputIntent.ConditionIdentifier);
        Assert.DoesNotContain('\\', PdfOutputIntent.ConditionIdentifier);
    }

    [Fact]
    public void The_goldens_are_committed_with_LF_endings_and_no_BOM()
    {
        // A CRLF golden passes the comparisons above on a Windows checkout with autocrlf and fails
        // on Linux, in files the repo-wide format gate does not read because no project contains
        // them.
        foreach (string golden in new[]
        {
            SpecFixtures.A2bVeraPdfOutputIntentGolden,
            SpecFixtures.A2bVeraPdfDestOutputProfileGolden,
        })
        {
            byte[] bytes = SpecFixtures.ReadAllBytes(golden);

            Assert.False(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, golden);
            Assert.DoesNotContain((byte)'\r', bytes);
            Assert.Equal((byte)'\n', bytes[^1]);
        }
    }

    [Fact]
    public void The_input_is_a_valid_IR_document()
    {
        // Checked in this assembly so the fixture does not depend on another one's discovery still
        // finding it — the same reason PDF/clip-nesting asserts it here too.
        IrValidationResult result = IrValidator.Validate(
            IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(SpecFixtures.A2bVeraPdfInput)));

        Assert.True(result.IsValid, string.Join('\n', result.Errors));
    }

    [Fact]
    public void The_input_is_one_US_Letter_page_of_opaque_DeviceRGB_fills()
    {
        // The output intent's whole job (FS-07 §5) is to say what this page's DeviceRGB operands
        // mean, so the fixture has to have some. A blank page would make every assertion above
        // hold over a document the intent characterises nothing in.
        IrPage page = Assert.Single(IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(SpecFixtures.A2bVeraPdfInput)).Pages);

        Assert.Equal(612, page.WidthPt);
        Assert.Equal(792, page.HeightPt);
        Assert.Equal(2, page.Ops.Count);
        Assert.All(page.Ops, static op => Assert.Equal(0xFFu, Assert.IsType<IrFillRectOp>(op).Rgba & 0xFFu));
    }

    /// <summary>A golden read as committed, with the trailing newline the file ends on removed.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>.</param>
    /// <returns>The one line the file holds.</returns>
    private static string Golden(string relativePath)
    {
        byte[] bytes = SpecFixtures.ReadAllBytes(relativePath);

        // The file is one line plus its terminator, and the terminator is asserted separately, so
        // the comparison is against the line — not against a value trimmed of whatever whitespace
        // happened to be there.
        Assert.Equal((byte)'\n', bytes[^1]);
        return Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1);
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal); at >= 0;
            at = text.IndexOf(value, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// Inflates a zlib stream with the <em>platform</em> decompressor.
    /// </summary>
    /// <remarks>
    /// Deliberately not the in-tree encoder's inverse, and there is no in-tree decoder to be one:
    /// FS-07 §8.4 needs a compressor whose output is fixed, not a codec. Inflating with
    /// <see cref="ZLibStream"/> is what makes this an oracle — the bytes are read back by an
    /// implementation that shares no code with the one that wrote them, so a self-consistent but
    /// non-conforming encoder fails here instead of agreeing with itself. ADR-015 §B's rejection of
    /// the platform compressor is about determinism of *emission*; nothing bars it from a test.
    /// </remarks>
    /// <param name="compressed">The zlib stream.</param>
    /// <returns>The original bytes.</returns>
    private static byte[] Inflate(byte[] compressed)
    {
        using var source = new MemoryStream(compressed);
        using var zlib = new ZLibStream(source, CompressionMode.Decompress);
        using var inflated = new MemoryStream();
        zlib.CopyTo(inflated);
        return inflated.ToArray();
    }
}
