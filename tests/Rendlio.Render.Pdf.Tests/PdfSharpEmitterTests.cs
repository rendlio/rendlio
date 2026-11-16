using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// <see cref="PdfSharpEmitter"/>'s own contract: the FS-07 §1 lifecycle, the §7 profile it refuses,
/// the §8.4 Flate route, the document it is bound to for FS-07 §5's table, and the four drawing and
/// registration members that belong to siblings — four members naming three owners between them,
/// which is why both cardinals appear below and neither stands for the other.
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
    public void The_PDF_A_profile_is_refused_rather_than_answered_with_PDF_1_7()
    {
        // FS-07 §7's checklist is F-PDF-a2b's. Accepting the profile and writing PDF 1.7 would be the
        // silent skip the four members below refuse, applied to the document layer's one parameter —
        // and this seam has no ReportBuilder to say so through, so throwing is the only honest
        // answer. PdfOutputIntent.ForProfile (RE-686) already refuses a profile it cannot serve; this
        // is the same rule at the document level.
        using var emitter = new PdfSharpEmitter(Document());

        NotSupportedException thrown = Assert.Throws<NotSupportedException>(
            () => emitter.BeginDoc(Meta(), PdfProfile.PdfA2b, true));

        Assert.Contains("F-PDF-a2b", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("lands with", thrown.Message, StringComparison.Ordinal);

        // Refused before any object was created: nothing is open afterwards.
        Assert.Throws<InvalidOperationException>(() => emitter.BeginPage(216, 144));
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

        // One call per page's content stream, and the bytes handed over are the operator text.
        Assert.Equal(document.Pages.Count, recorder.Calls.Count);
        Assert.All(recorder.Calls, call => Assert.StartsWith(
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
    public void The_four_unimplemented_members_throw_and_name_their_owner()
    {
        // A silent no-op would let a fixture pass because nothing was drawn, which is the failure
        // mode FS-00 §10 exists to prevent. Each message has to name the sibling that lands it, so
        // that whoever hits one knows where the work is rather than that it is missing.
        //
        // FOUR members, THREE owners: EmbedFont -> F-PDF-embed-subset, RegisterImage and Image ->
        // F-PDF-images, TextRun -> F-PDF-tounicode. FillPath, StrokePath and Line were rows of this
        // list until the FS-07 §4 paths-and-strokes child (RE-683) landed them on PdfContentWriter;
        // they route there now, and Fs07DoubleRunGateTests reads what they write back out of the
        // produced document against PDF/dash-strokes' golden. The row list below is the falsifiable
        // half, so it is what the name counts.
        using var emitter = new PdfSharpEmitter(Document());
        emitter.BeginDoc(Meta(), PdfProfile.Pdf17, true);
        emitter.BeginPage(216, 144);

        IReadOnlyList<(string Member, Action Call)> rows =
        [
            ("EmbedFont", () => emitter.EmbedFont(
                0, default, "ABCDEF", [], new Dictionary<ushort, string>(),
                new Dictionary<ushort, ushort>(), 1000)),
            ("RegisterImage", () => emitter.RegisterImage(new IrImage(0, "png", new string('0', 64), []))),
            ("TextRun", () => emitter.TextRun(TextOp())),
            ("Image", () => emitter.Image(0, new IrRect(0, 0, 1, 1))),
        ];

        foreach ((string member, Action call) in rows)
        {
            NotSupportedException thrown = Assert.Throws<NotSupportedException>(call);

            Assert.Contains(member, thrown.Message, StringComparison.Ordinal);
            Assert.Contains("lands with", thrown.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_id_rewrite_guard_refuses_an_object_that_moved()
    {
        // ADR-001 Addendum A §A.4's second assertion, and the row that says it can fail. The
        // assertion this replaced compared pdf.Length before and after the rewrite, which is a
        // length the CLR fixes for the lifetime of the call: no edit to ReplaceXmpIdLiterals could
        // ever have reddened it. What a byte-moving rewrite moves is the metadata OBJECT, and this
        // is that comparison with a span the object does not occupy.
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

    /// <summary>A minimal text op, only so an unimplemented row has something to refuse.</summary>
    /// <returns>The op.</returns>
    private static IrTextOp TextOp() => new(0, 10, 0x000000FFu, 0, 0, IrTextDirection.Ltr, "x", []);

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
