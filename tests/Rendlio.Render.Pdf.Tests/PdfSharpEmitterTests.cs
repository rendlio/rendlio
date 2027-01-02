using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfSharpEmitter"/>'s own contract: the FS-07 §1 lifecycle, the §7 profile it refuses,
/// the §8.4 Flate route, the document it is bound to for FS-07 §5's table, and the two image
/// members that still belong to a sibling. The font half of what used to be four placeholders —
/// <c>EmbedFont</c> and <c>TextRun</c> — landed with
/// <c>F-PDF-embed-subset</c>/<c>F-PDF-tounicode</c> (RE-688) and has its own file,
/// <c>PdfSharpEmitterFontTests</c>.
/// </summary>
/// <remarks>
/// The determinism clauses have their own files — <see cref="Fs07DeterminismTests"/>,
/// <see cref="Fs07ObjectOrderTests"/>, <see cref="Fs07NonDeterministicModeTests"/> and
/// <see cref="Fs07DoubleRunGateTests"/> — so a red test names the clause it broke.
/// </remarks>
public class PdfSharpEmitterTests
{
    private const string Fixture = "PDF/deterministic-double-run";

    [Fact]
    public void A_null_compressor_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => new PdfSharpEmitter(Document(), null!));
    }

    [Fact]
    public void A_page_with_more_content_than_it_may_have_ends_the_document_and_is_named()
    {
        // Each page is counted by itself: the first one is as large as the second would be before its last line.
        Assert.Equal(2, Refused(mostBytes: Written(rectangles: 3)));
        Assert.Equal(1, Refused(mostBytes: Written(rectangles: 3) - 1));
        Assert.Equal(0, Refused(mostBytes: Written(rectangles: 4)));
        Assert.Equal(0, Refused(mostBytes: long.MaxValue));

        using var unlimited = new PdfSharpEmitter(Document());
        Assert.Equal(Array.MaxLength, unlimited.MaxPageContentBytes);

        static long Written(int rectangles)
        {
            var page = new PdfContentWriter(144.0, PdfExtGStateTable.Empty);
            for (int at = 0; at < rectangles; at++)
            {
                page.FillRect(new IrRect(1.0, 2.0, 3.0, 4.0), 0x4472C4FFu);
            }

            return page.ToUtf8Bytes().Length;
        }

        // The number of the page that is refused, or 0.
        static int Refused(long mostBytes)
        {
            using var emitter = new PdfSharpEmitter(Document()) { MaxPageContentBytes = mostBytes };
            emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
            try
            {
                foreach (int rectangles in new[] { 3, 4 })
                {
                    emitter.BeginPage(216.0, 144.0);
                    for (int at = 0; at < rectangles; at++)
                    {
                        emitter.FillRect(new IrRect(1.0, 2.0, 3.0, 4.0), 0x4472C4FFu);
                    }

                    emitter.EndPage();
                }

                return 0;
            }
            catch (PdfPageContentException large)
            {
                Assert.Equal(mostBytes, large.MaxBytes);
                return large.Page;
            }
        }
    }

    [Fact]
    public void A_null_document_is_refused()
    {
        // The document is what FS-07 §5's table is collected from, and there is no constructor
        // without one: an emitter built without a document could only ever be right for a display
        // list that paints nothing translucent, and its failure would be a refusal inside the first
        // translucent op naming a table that was never collected. A null is refused by name, before
        // anything is collected, on both constructors.
        Assert.Throws<ArgumentNullException>(() => new PdfSharpEmitter(null!));
        Assert.Throws<ArgumentNullException>(() => new PdfSharpEmitter(null!, PinnedFlate.Instance));
    }

    [Fact]
    public void A_null_meta_is_refused()
    {
        using var emitter = new PdfSharpEmitter(Document());

        Assert.Throws<ArgumentNullException>(() => emitter.BeginDoc(null!, PdfProfile.Pdf17, true));
    }

    [Fact]
    public void The_PDF_A_profile_is_answered_and_the_difference_is_the_pdfaid_alone()
    {
        // This emitter refused PdfProfile.PdfA2b until FS-07 §7's checklist landed (RE-690), and the
        // refusal is gone rather than relaxed: every row of §7 is now either unconditional in the
        // emitter — the OutputIntent, the embedded subsets, the CIDSet, the absent encryption and
        // actions, the alpha restriction, the operator table — or is the one thing the profile
        // decides, which is whether the XMP packet carries a pdfaid identification. So the two
        // profiles produce the same document apart from that description, and this is the assertion
        // that keeps the claim honest: a PdfA2b branch that quietly wrote something else would
        // widen this diff.
        //
        // Fs07PdfA2bChecklistTests is where each row is read; this is the document-layer statement
        // that there is no second code path for a reader of BeginDoc to look for.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        byte[] pdf17 = PdfEmission.Emit(document, meta, true, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));
        byte[] pdfA2b = PdfEmission.Emit(document, meta, true, PdfProfile.PdfA2b, SpecFixtures.PayloadsFor(document));

        Assert.NotEqual(pdf17, pdfA2b);
        Assert.True(pdfA2b.Length > pdf17.Length, "the pdfaid description makes the PdfA2b document longer");

        string under17 = System.Text.Encoding.Latin1.GetString(pdf17);
        string underA2b = System.Text.Encoding.Latin1.GetString(pdfA2b);

        Assert.DoesNotContain("pdfaid", under17, StringComparison.Ordinal);
        Assert.Contains("<pdfaid:part>2</pdfaid:part>", underA2b, StringComparison.Ordinal);

        // Everything up to the metadata object is byte-identical: the pdfaid description is inside
        // the last object, so the two files diverge there and nowhere earlier.
        int metadata = underA2b.IndexOf("/Type/Metadata", StringComparison.Ordinal);
        Assert.True(metadata > 0, "the produced document carries no metadata object");
        Assert.Equal(pdf17[..metadata], pdfA2b[..metadata]);
    }

    [Fact]
    public void A_profile_outside_the_enum_is_refused()
    {
        // The parameter is read in full: a value PdfProfile does not declare is an engine defect —
        // FS-10 §2's --format maps pdf and pdfa onto the two declared values — and it is named as
        // one rather than falling through to a PDF 1.7 document.
        using var emitter = new PdfSharpEmitter(Document());

        Assert.Throws<ArgumentOutOfRangeException>(() => emitter.BeginDoc(Meta(), (PdfProfile)2, true));
    }

    [Fact]
    public void Every_stream_goes_through_the_IFlate_seam()
    {
        // ADR-001 Addendum A §A.6 instruction 7's second half, which is the one an emitter can fail
        // while looking correct: "having the seam is not the same as using it" — an emitter that
        // lets PdfSharp compress does not satisfy FS-07 §8.4 however good the in-tree encoder is.
        // A recording IFlate is the only way to tell the two apart from outside.
        var recorder = new RecordingFlate();
        DocumentIr document = PdfEmission.Input(Fixture);

        using var emitter = new PdfSharpEmitter(document, recorder);
        PdfEmission.Play(document, PdfEmission.DeterministicMeta(document), true, emitter);

        // One call per page's content stream, plus one for FS-07 §7 row 3's ICC profile — which
        // ADR-015 §A measured the platform compressor diverging on across operating systems, so it
        // is one of §8.4's examples rather than an exception to it. The XMP packet is the one stream
        // in a produced document that does NOT come through here, and that is ISO 19005-2 §6.6.2.3's
        // rule rather than an omission: the document-level metadata stream is unfiltered so a reader
        // that understands nothing of PDF can still find the packet in the raw bytes.
        Assert.Equal(document.Pages.Count + 1, recorder.Calls.Count);
        Assert.Equal(
            BundledIccProfile.Bytes.ToArray(),
            Assert.Single(recorder.Calls, call => call.Length == BundledIccProfile.Bytes.Length));
        Assert.All(
            recorder.Calls.Where(call => call.Length != BundledIccProfile.Bytes.Length),
            call => Assert.StartsWith(
                "1 0 0 -1 0 ",
                System.Text.Encoding.UTF8.GetString(call),
                StringComparison.Ordinal));
    }

    [Fact]
    public void A_substituted_compressor_changes_the_file()
    {
        // The negative of the test above: if the seam were bypassed, substituting it would change
        // nothing. This one substitutes a compressor whose output differs from PinnedFlate's and
        // watches the file move.
        DocumentIr document = PdfEmission.Input(Fixture);
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);

        byte[] pinned = PdfEmission.Emit(document, meta, deterministic: true);

        using var emitter = new PdfSharpEmitter(document, new StoredFlate());
        byte[] stored = PdfEmission.Play(document, meta, true, emitter);

        Assert.NotEqual(pinned, stored);
    }

    [Fact]
    public void The_page_box_is_the_pages_own_size_in_points()
    {
        // FS-00 §6: points everywhere. A page handed 216 x 144 that arrived in the file as anything
        // else would put every coordinate in the content stream at the wrong scale, and the flip
        // prefix — which PdfContentWriter writes from the same number — would compensate for a page
        // height the box does not have.
        DocumentIr document = PdfEmission.Input(Fixture);
        var file = new PdfFile(PdfEmission.Emit(document));

        IReadOnlyList<PdfObject> pages =
        [
            .. file.Objects.Where(o => string.Equals(o.Type, "Page", StringComparison.Ordinal)),
        ];

        Assert.Equal(document.Pages.Count, pages.Count);
        Assert.Contains("/MediaBox[0 0 216 144]", pages[0].Body, StringComparison.Ordinal);
        Assert.Contains("/MediaBox[0 0 144 216]", pages[1].Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(double.NaN, 144.0)]
    [InlineData(216.0, double.NaN)]
    [InlineData(double.PositiveInfinity, 144.0)]
    [InlineData(216.0, double.NegativeInfinity)]
    public void A_non_finite_page_size_is_refused(double widthPt, double heightPt)
    {
        // It would reach the /MediaBox as a token no reader can parse. FS-08 §7's validator should
        // have refused the document long before here, so this guards an engine defect rather than a
        // user's input — which is why it throws instead of reporting.
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);

        Assert.Throws<ArgumentOutOfRangeException>(() => emitter.BeginPage(widthPt, heightPt));
    }

    [Fact]
    public void An_op_outside_a_page_is_refused()
    {
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);

        Assert.Throws<InvalidOperationException>(() => emitter.FillRect(new IrRect(0, 0, 1, 1), 0xFFFFFFFFu));
        Assert.Throws<InvalidOperationException>(emitter.Save);
        Assert.Throws<InvalidOperationException>(emitter.EndPage);
    }

    [Fact]
    public void A_page_without_a_document_is_refused()
    {
        using var emitter = new PdfSharpEmitter(Document());

        Assert.Throws<InvalidOperationException>(() => emitter.BeginPage(216, 144));
        Assert.Throws<InvalidOperationException>(() => emitter.EndDoc());
    }

    [Fact]
    public void Two_BeginDoc_calls_are_refused()
    {
        // FS-07 §1 opens the document once. A second one would inherit the first document's objects,
        // so the file would carry two pages' worth of a one-page display list.
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);

        Assert.Throws<InvalidOperationException>(() => emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true));
    }

    [Fact]
    public void An_overlapping_BeginPage_is_refused()
    {
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);

        Assert.Throws<InvalidOperationException>(() => emitter.BeginPage(216, 144));
    }

    [Fact]
    public void EndDoc_with_a_page_still_open_is_refused()
    {
        // The page's content stream would be missing and the page object would reference nothing —
        // a structurally broken file that the double-run gate would happily emit twice.
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);
        emitter.FillRect(new IrRect(0, 0, 216, 144), 0xFFFFFFFFu);

        Assert.Throws<InvalidOperationException>(() => emitter.EndDoc());
    }

    [Fact]
    public void A_document_with_no_pages_is_refused_rather_than_saved()
    {
        // FS-08 §3's page array states no minimum and IrValidator checks none, so a display list
        // with no pages is a document this emitter can be handed — and a PDF whose page tree has no
        // children is a file a viewer refuses. It is refused at EndDoc instead, before any bytes
        // are returned. Only the refusal is asserted: today's sentence is PdfSharp's own, and this
        // row exists so that a change to "saved a page-less file" is a red test rather than a
        // silently broken document.
        DocumentIr pageless = new(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            [],
            [],
            []);

        using var emitter = new PdfSharpEmitter(pageless);
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);

        Assert.Throws<InvalidOperationException>(() => emitter.EndDoc());
    }

    [Fact]
    public void A_second_EndDoc_is_refused()
    {
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);
        emitter.FillRect(new IrRect(0, 0, 216, 144), 0xFFFFFFFFu);
        emitter.EndPage();
        emitter.EndDoc();

        Assert.Throws<InvalidOperationException>(() => emitter.EndDoc());
    }

    [Fact]
    public void Use_after_Dispose_is_refused()
    {
        var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.Dispose();

        Assert.Throws<ObjectDisposedException>(() => emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true));
        Assert.Throws<ObjectDisposedException>(() => emitter.BeginPage(216, 144));
    }

    [Fact]
    public void Dispose_is_idempotent()
    {
        var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);

        emitter.Dispose();
        emitter.Dispose();
    }

    [Fact]
    public void EndDoc_after_Dispose_is_refused_as_disposed()
    {
        // Dispose releases the PdfDocument, so the one member that would save it has to say the
        // emitter is gone rather than that no document is open — a caller that disposed early and
        // then asked for the bytes is a lifetime bug, and ObjectDisposedException is its name.
        var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);
        emitter.EndPage();
        emitter.Dispose();

        Assert.Throws<ObjectDisposedException>(() => emitter.EndDoc());
    }

    [Fact]
    public void An_unbalanced_restore_inside_a_page_is_refused()
    {
        // PdfContentWriter's rule, reached through the emitter: a `Q` with no `q` underflows the
        // viewer's graphics-state stack. FS-08 §7 balances them and IrValidator reports it, so a
        // document arriving here unbalanced was never validated.
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);

        Assert.Throws<InvalidOperationException>(emitter.Restore);
    }

    [Fact]
    public void An_unclosed_save_at_the_end_of_a_page_is_refused()
    {
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);
        emitter.Save();

        Assert.Throws<InvalidOperationException>(emitter.EndPage);
    }

    [Fact]
    public void A_translucent_op_the_documents_table_lacks_is_refused_rather_than_painted_opaque()
    {
        // The engine-bug arm of FS-07 §5's two-pass shape: this emitter was constructed over
        // PDF/deterministic-double-run, whose every fill is opaque, so its table holds no state —
        // and it is then handed a translucent fill. Writing no `gs` would paint the op opaque, the
        // silent approximation FS-00 §10 forbids; inventing a name would reference an object the
        // document does not carry. PdfExtGStateTable.NameFor refuses, through PdfContentWriter, and
        // the message names the alpha and the table it is missing from. This row replaced the
        // refusal the emitter carried while §5's document half was a sibling's: a translucent op is
        // not refused for being translucent any more, only for belonging to another document.
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(
            () => emitter.FillRect(new IrRect(0, 0, 216, 144), 0xFFFFFF80u));

        Assert.Contains("No ExtGState was collected for alpha 128", refused.Message, StringComparison.Ordinal);
        Assert.Contains("0 state(s)", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_translucent_op_of_the_constructed_document_writes_its_gs_and_the_page_names_the_state()
    {
        // The positive half, through a whole document: constructed over PDF/alpha-extgstate and
        // played it, the emitter writes FS-07 §4's `gs` operands into the page's stream and §5's
        // objects into the file, and the page's /Resources names them. Fs07ObjectOrderTests reads
        // the objects' place in §8.3's order and their contents; Fs07DoubleRunGateTests reads the
        // stream against the fixture's golden; this is the emitter-level statement that the route
        // from the seam to both halves of §5 exists at all.
        DocumentIr document = PdfEmission.Input(SpecFixtures.AlphaExtGState);
        var file = new PdfFile(PdfEmission.Emit(document));

        PdfObject page = Assert.Single(file.Objects, o => string.Equals(o.Type, "Page", StringComparison.Ordinal));
        Assert.Contains("/ExtGState", page.Body, StringComparison.Ordinal);
        Assert.Contains("/GS1 ", page.Body, StringComparison.Ordinal);

        Match contents = Regex.Match(page.Body, @"/Contents\s+(\d+)\s+0\s+R", RegexOptions.None);
        Assert.True(contents.Success, "the page names no content stream: " + page.Body);

        string text = PdfStreams.InflateToText(PdfStreams.StreamBytes(
            file,
            file.Object(int.Parse(contents.Groups[1].Value, CultureInfo.InvariantCulture))));

        // The three names, in the fixture's paint order — the middle alpha first, which is what
        // tells §5's ascending names from first-use ones (the fixture README's whole point).
        Assert.Equal(
            ["/GS2 gs", "/GS1 gs", "/GS3 gs", "/GS2 gs", "/GS2 gs", "/GS3 gs", "/GS1 gs"],
            text.Split('\n').Where(line => line.EndsWith(" gs", StringComparison.Ordinal)));
    }

    [Fact]
    public void No_member_of_the_seam_refuses_a_document_it_is_handed_any_more()
    {
        // This test is the flipped form of the one that used to assert two NotSupportedExceptions
        // here — RegisterImage and Image, naming F-PDF-images as the sibling that would land them.
        // FillPath, StrokePath and Line had left that list when the FS-07 §4 paths-and-strokes child
        // (RE-683) landed them on PdfContentWriter; EmbedFont and TextRun left it when the font
        // child (RE-688) landed §4's TextRun row; these two left it with §6's table (RE-1231), so
        // the list is now empty and what is asserted is the emptiness.
        //
        // An unregistered id is deliberately NOT a NotSupportedException: it is a contract
        // violation of FS-07 §1 (IrValidator refuses it upstream, FS-08 §7), so it is an
        // InvalidOperationException like every other "this document was validated against a
        // different table" refusal on this type.
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);

        // A payload §6's table cannot reach — empty bytes, hence no header — is registered rather
        // than refused, because FS-00 §10 does not let unsupported content stop a page.
        emitter.RegisterImage(new IrImage(0, "png", new string('0', 64), []));
        emitter.BeginPage(216, 144);
        emitter.Image(0, new IrRect(0, 0, 1, 1));
        emitter.EndPage();

        Assert.Equal(
            PdfImageFallback.UnreadableHeader,
            Assert.Single(emitter.ImageOutcomes).Fallback);

        // The emptiness, stated over the source rather than inferred from the two calls above: the
        // helper that worded every such refusal is gone, so a row re-added as "not implemented"
        // would have to re-introduce the sentence and would redden here. Reading src/ is what makes
        // this a claim about the shipped type and not about this test's own reachability.
        string source = SpecFixtures.ReadRepositoryText("src/Rendlio.Render.Pdf/PdfSharpEmitter.cs");

        Assert.DoesNotContain("is not implemented by this emitter", source, StringComparison.Ordinal);
        Assert.DoesNotContain("NotSupportedException(", source, StringComparison.Ordinal);
    }

    [Fact]
    public void The_id_rewrite_guard_refuses_an_object_that_moved()
    {
        // ADR-001 Addendum A §A.4's second assertion, and the row that says it can fail. The
        // assertion this replaced compared pdf.Length before and after the id pass, which is a
        // length the CLR fixes for the lifetime of the call: no edit to that pass could ever have
        // reddened it — and less than ever now that it only reads. What a byte-moving rewrite moves
        // is the metadata OBJECT, and this is that comparison with a span the object does not
        // occupy. The rewrite that can move it is ReplaceMetadataPacket, which runs before this.
        byte[] pdf = PdfEmission.Emit(Fixture);
        Range located = PdfBytes.MetadataObject(pdf) ?? throw new InvalidOperationException(
            "the emission carries no /Metadata object, so this row has nothing to move");

        (int start, int length) = located.GetOffsetAndLength(pdf.Length);

        InvalidOperationException moved = Assert.Throws<InvalidOperationException>(
            () => PdfSharpEmitter.RefuseAMovedMetadataObject(pdf, start..(start + length - 1)));

        Assert.Contains("moved the metadata object", moved.Message, StringComparison.Ordinal);
        Assert.Contains("ADR-001 Addendum A §A.4", moved.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_id_rewrite_guard_refuses_a_file_it_can_no_longer_walk()
    {
        // The other branch, and the reason the guard re-locates the object rather than trusting the
        // span it was handed: a rewrite that ran past the literal and clobbered the endobj closing
        // the object leaves a file whose structure no longer describes where that object ends. The
        // walk reads the object by its own syntax — its dictionary, then exactly the /Length the
        // dictionary states, then endstream — and requires endobj to be the next keyword, so six
        // other bytes there are refused by name; this pins that the message names them.
        byte[] pdf = PdfEmission.Emit(Fixture);
        Range located = PdfBytes.MetadataObject(pdf) ?? throw new InvalidOperationException(
            "the emission carries no /Metadata object, so this row has nothing to damage");

        (int start, int length) = located.GetOffsetAndLength(pdf.Length);

        // Six bytes of `endobj`, overwritten in place, which is what a shifted tail would do to it.
        System.Text.Encoding.Latin1.GetBytes("xxxxxx").CopyTo(pdf, start + length - "endobj".Length);

        InvalidOperationException walked = Assert.Throws<InvalidOperationException>(
            () => PdfSharpEmitter.RefuseAMovedMetadataObject(pdf, located));

        Assert.Contains("is not closed by an endobj", walked.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The document the lifecycle tests construct their emitter over: the opaque two-page fixture,
    /// whose FS-07 §5 table is empty, so nothing about those tests' subject depends on it.
    /// </summary>
    /// <returns>The display list.</returns>
    private static DocumentIr Document() => PdfEmission.Input(Fixture);

    /// <summary>Metadata for the lifecycle tests, whose subject is not the metadata.</summary>
    /// <returns>The metadata.</returns>
    private static PdfDocMeta Meta() => new(
        null,
        PdfEmission.Producer,
        PdfEmission.Creator,
        PdfDates.DeterministicInstant,
        PdfDates.DeterministicInstant,
        new byte[PdfDocMeta.DocumentIdLength]);

    /// <summary>An <see cref="IFlate"/> that records what it was handed and then compresses normally.</summary>
    private sealed class RecordingFlate : IFlate
    {
        /// <summary>The buffers handed over, in call order.</summary>
        internal List<byte[]> Calls { get; } = [];

        /// <inheritdoc/>
        public byte[] Compress(ReadOnlySpan<byte> data)
        {
            Calls.Add(data.ToArray());
            return PinnedFlate.Instance.Compress(data);
        }
    }

    /// <summary>
    /// An <see cref="IFlate"/> that emits an RFC 1950 stream of stored blocks — valid, decodable,
    /// and different from <see cref="PinnedFlate"/>'s output for any non-trivial input.
    /// </summary>
    private sealed class StoredFlate : IFlate
    {
        /// <inheritdoc/>
        public byte[] Compress(ReadOnlySpan<byte> data)
        {
            // 0x78 0x01: deflate, 32 KiB window, "fastest" level bits — a legal zlib header whose
            // FLEVEL differs from the encoder under test, which is enough on its own.
            List<byte> output = [0x78, 0x01];

            int at = 0;
            do
            {
                int block = Math.Min(0xFFFF, data.Length - at);
                bool last = at + block >= data.Length;

                output.Add((byte)(last ? 1 : 0));
                output.Add((byte)(block & 0xFF));
                output.Add((byte)((block >> 8) & 0xFF));
                output.Add((byte)(~block & 0xFF));
                output.Add((byte)((~block >> 8) & 0xFF));
                output.AddRange(data.Slice(at, block));

                at += block;
            }
            while (at < data.Length);

            uint a = 1;
            uint b = 0;
            foreach (byte value in data)
            {
                a = (a + value) % 65521;
                b = (b + a) % 65521;
            }

            output.Add((byte)(b >> 8));
            output.Add((byte)(b & 0xFF));
            output.Add((byte)(a >> 8));
            output.Add((byte)(a & 0xFF));

            return [.. output];
        }
    }
}
