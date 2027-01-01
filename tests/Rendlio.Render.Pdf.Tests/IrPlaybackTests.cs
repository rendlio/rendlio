using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §1's playback rules, asserted as a call sequence.
/// </summary>
/// <remarks>
/// The oracle is <c>spec/fixtures/IR/zorder-standard</c>: it carries all nine ops of FS-08 §3.1 in
/// §5 z-order, it is already listed against <c>F-PDF-ir-emit</c>, and its golden was authored from
/// the FS rather than captured from this code. Playing it and comparing the recording with the
/// committed op array is FS-00 §11's "targeted assertions" limb — this front creates no fixture
/// because a contract is not a feature occurrence.
/// </remarks>
public class IrPlaybackTests
{
    private static readonly PdfDocMeta Meta = new(
        Title: "Z-order standard",
        Producer: "Rendlio Sheets 0.0.0",
        Creator: "Rendlio Sheets",
        CreationDate: DateTimeOffset.UnixEpoch,
        ModDate: DateTimeOffset.UnixEpoch,
        DocumentId: new byte[PdfDocMeta.DocumentIdLength]);

    /// <summary>For the documents that declare no font, so no payload can be missing.</summary>
    private static readonly IReadOnlyDictionary<int, PdfFontPayload> NoFonts = new Dictionary<int, PdfFontPayload>();

    [Fact]
    public void Play_walks_the_document_in_the_order_section_1_states()
    {
        // "EmbedFont for every fonts[] entry in array order, then RegisterImage for images[] in
        // array order, then pages in order" — bracketed by the one BeginDoc and the one EndDoc that
        // make it a document. zorder-standard has two fonts, one image and one page of sixteen ops.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        string[] expected =
        [
            nameof(IPdfEmitter.BeginDoc),
            nameof(IPdfEmitter.EmbedFont),
            nameof(IPdfEmitter.EmbedFont),
            nameof(IPdfEmitter.RegisterImage),
            nameof(IPdfEmitter.BeginPage),
            nameof(IPdfEmitter.FillRect),
            nameof(IPdfEmitter.Line),
            nameof(IPdfEmitter.Line),
            nameof(IPdfEmitter.FillRect),
            nameof(IPdfEmitter.FillRect),
            nameof(IPdfEmitter.FillRect),
            nameof(IPdfEmitter.Line),
            nameof(IPdfEmitter.Line),
            nameof(IPdfEmitter.TextRun),
            nameof(IPdfEmitter.FillPath),
            nameof(IPdfEmitter.Save),
            nameof(IPdfEmitter.ClipRect),
            nameof(IPdfEmitter.Image),
            nameof(IPdfEmitter.Restore),
            nameof(IPdfEmitter.StrokePath),
            nameof(IPdfEmitter.TextRun),
            nameof(IPdfEmitter.EndPage),
            nameof(IPdfEmitter.EndDoc),
        ];

        Assert.Equal(expected, recorder.Calls);
    }

    [Fact]
    public void Play_asks_before_each_page_and_stops_when_the_answer_is_an_exception()
    {
        // FS-12 §6 item 4: a long document ends at a page and not at the end of the document.
        DocumentIr one = SpecFixtures.ZOrderStandard();
        DocumentIr document = one with { Pages = [one.Pages[0], one.Pages[0], one.Pages[0]] };
        using RecordingEmitter recorder = new();
        int asked = 0;

        Assert.Throws<OperationCanceledException>(() => IrPlayback.Play(
            document,
            recorder,
            Meta,
            PdfProfile.Pdf17,
            SpecFixtures.PayloadsFor(document),
            () =>
            {
                if (++asked == 3)
                {
                    throw new OperationCanceledException();
                }
            }));

        Assert.Equal(2, recorder.Calls.Count(static call => call == nameof(IPdfEmitter.EndPage)));
        Assert.DoesNotContain(nameof(IPdfEmitter.EndDoc), recorder.Calls);
    }

    [Theory]
    [InlineData(999, 1)]
    [InlineData(1_000, 2)]
    [InlineData(2_500, 3)]
    public void Play_asks_inside_a_page_too_once_for_every_thousand_ops(int ops, int asked)
    {
        // FS-12 §6 item 4: one page can hold the text of a thousand shapes.
        DocumentIr one = SpecFixtures.ZOrderStandard();
        DocumentIr document = one with { Pages = [one.Pages[0] with { Ops = [.. Enumerable.Repeat<IrOp>(new IrSaveOp(), ops)] }] };
        using RecordingEmitter recorder = new();
        int calls = 0;

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document), () => calls++);

        Assert.Equal(asked, calls);
    }

    [Theory]
    [InlineData("fillPath", 99_900, 3)]
    [InlineData("strokePath", 99_900, 3)]
    [InlineData("text", 99_900, 3)]
    [InlineData("text", 49_900, 2)]
    [InlineData("text", 49_899, 1)]
    public void Play_counts_the_segments_and_the_glyphs_that_an_op_holds(string kind, int held, int asked)
    {
        // One line of a turned text is one path of a million segments, so a page of a few ops can take as long as one
        // of thousands.
        IrPathSeg[] path = [new('M', [0.0, 0.0]), .. Enumerable.Repeat(new IrPathSeg('L', [1.0, 1.0]), held - 1)];
        DocumentIr one = SpecFixtures.ZOrderStandard();
        IrOp op = kind switch
        {
            "fillPath" => one.Pages[0].Ops.OfType<IrFillPathOp>().First() with { Path = path },
            "strokePath" => one.Pages[0].Ops.OfType<IrStrokePathOp>().First() with { Path = path },
            _ => one.Pages[0].Ops.OfType<IrTextOp>().First() with { Glyphs = [.. Enumerable.Repeat(new IrGlyph(1, 1.0, 0.0, 0.0), held)] },
        };
        DocumentIr document = one with { Pages = [one.Pages[0] with { Ops = [op, op] }] };
        using RecordingEmitter recorder = new();
        int calls = 0;

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document), () => calls++);

        Assert.Equal(asked, calls);
    }

    [Fact]
    public void Play_replays_every_op_of_the_golden_in_the_order_the_file_carries()
    {
        // The independent half: the expected tokens are scanned out of the committed JSON text, so
        // this compares the recording with the bytes on disk rather than with the reader that
        // produced the document it played.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        IReadOnlyList<string> golden = SpecFixtures.GoldenOpTokens(SpecFixtures.ZOrderStandardGolden);

        Assert.Equal(16, golden.Count);
        Assert.Equal(golden, recorder.Ops.Select(static op => op.Op));
    }

    [Fact]
    public void Play_hands_the_emitter_every_argument_of_every_op_unchanged()
    {
        // The recorder rebuilds each op from the arguments it was called with, so equality here is
        // "the driver passed the op through, member for member". FS-08 §3.1 compares an op's
        // collections by reference, which makes this stricter than it looks: a copied path or a
        // materialised dash list would not compare equal.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        Assert.Equal(document.Pages[0].Ops, recorder.Ops);
    }

    [Fact]
    public void Play_passes_an_ops_own_collections_rather_than_copies()
    {
        // Said directly, because the equality above only implies it. A driver that copied would
        // cost an allocation per op on every page of every document and buy nothing.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        IrStrokePathOp sourceStroke = document.Pages[0].Ops.OfType<IrStrokePathOp>().Single();
        IrStrokePathOp playedStroke = recorder.Ops.OfType<IrStrokePathOp>().Single();
        IrTextOp sourceText = document.Pages[0].Ops.OfType<IrTextOp>().First();
        IrTextOp playedText = recorder.Ops.OfType<IrTextOp>().First();

        Assert.Same(sourceStroke.Path, playedStroke.Path);
        Assert.Same(sourceStroke.Dash, playedStroke.Dash);
        Assert.Same(sourceText, playedText);
    }

    [Fact]
    public void Play_carries_the_cap_and_join_the_stroke_op_declares()
    {
        // The one place FS-07 §1's original block dropped IR data: it spelled StrokePath without
        // cap or join, while FS-08 §3.1 puts both on the op and this fixture's chart stroke uses
        // round/bevel. What an emitter WRITES for them was FS-07 §4's question, and OPEN-5 has
        // since answered it: both back-ends draw the value the op carries, §4 as its `J`/`j`
        // operands and §11 as the matching SKStrokeCap/SKStrokeJoin. That makes this seam the
        // thing the answer is built on rather than the thing that keeps it reachable — an emitter
        // handed a constant here could not draw the op's cap however §4 were written.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        IrStrokePathOp stroke = recorder.Ops.OfType<IrStrokePathOp>().Single();

        Assert.Equal(IrLineCap.Round, stroke.Cap);
        Assert.Equal(IrLineJoin.Bevel, stroke.Join);
        Assert.Equal<double>([3.0, 1.5], stroke.Dash!);
    }

    [Fact]
    public void Play_carries_a_solid_stroke_as_an_absent_dash_not_an_empty_one()
    {
        // FS-08 §3.1 spells solid as no dash and FS-08 §7 makes a present-but-empty dash a
        // validation error, so the two states have to stay distinguishable at the seam. That is why
        // the contract's dash parameter is nullable where FS-07 §1's block was not.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        Assert.Equal(4, recorder.Ops.OfType<IrLineOp>().Count());
        Assert.All(recorder.Ops.OfType<IrLineOp>(), static line => Assert.Null(line.Dash));
    }

    [Fact]
    public void Play_embeds_every_font_in_array_order_and_gives_each_its_own_payload()
    {
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        Assert.Equal<int>([0, 1], recorder.Fonts.Select(static font => font.FontId));
        Assert.Equal<string>(["SUBSEA", "SUBSEB"], recorder.Fonts.Select(static font => font.SubsetTag));
        Assert.Equal<byte>([0, 0x00, 0x01, 0x00], recorder.Fonts[0].SubsetBytes.ToArray());
        Assert.Equal<byte>([1, 0x00, 0x01, 0x00], recorder.Fonts[1].SubsetBytes.ToArray());
        Assert.Equal<ushort>([0, 2], recorder.Fonts[1].UsedGids);
        Assert.Equal("1", recorder.Fonts[1].GidToUnicode[2]);

        // RE-765's two arguments, pinned the way the five above are. They need their own assertions
        // more than the others do, not less: the type checker is the only thing standing behind
        // `gidToAdvance`, and behind `unitsPerEm` — the one `ushort` in the payload — there is
        // nothing at all. Handing every emitter an empty map and a literal 1000 in place of both
        // leaves this assembly entirely green, so the em is asserted across both fonts rather than
        // one, which is what makes a hard-coded value visible.
        Assert.Equal<ushort>([1000, 1001], recorder.Fonts.Select(static font => font.UnitsPerEm));
        Assert.Equal<ushort>(401, recorder.Fonts[1].GidToAdvance[0]);
        Assert.Equal<ushort>(501, recorder.Fonts[1].GidToAdvance[2]);
    }

    [Fact]
    public void Play_registers_every_image_in_array_order_with_the_IR_record_itself()
    {
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        Assert.Same(document.Images[0], Assert.Single(recorder.Images));
    }

    [Fact]
    public void Play_brackets_every_page_and_keeps_them_in_document_order()
    {
        DocumentIr document = Document(
            deterministic: true,
            new IrPage(100.0, 50.0, [new IrSaveOp(), new IrRestoreOp()]),
            new IrPage(200.0, 300.0, []),
            new IrPage(72.0, 72.0, [new IrSaveOp()]));
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.PdfA2b, NoFonts);

        Assert.Equal<string>(
            [
                nameof(IPdfEmitter.BeginDoc),
                nameof(IPdfEmitter.BeginPage),
                nameof(IPdfEmitter.Save),
                nameof(IPdfEmitter.Restore),
                nameof(IPdfEmitter.EndPage),
                nameof(IPdfEmitter.BeginPage),
                nameof(IPdfEmitter.EndPage),
                nameof(IPdfEmitter.BeginPage),
                nameof(IPdfEmitter.Save),
                nameof(IPdfEmitter.EndPage),
                nameof(IPdfEmitter.EndDoc),
            ],
            recorder.Calls);

        Assert.Equal<RecordingEmitter.PageSize>(
            [
                new RecordingEmitter.PageSize(100.0, 50.0),
                new RecordingEmitter.PageSize(200.0, 300.0),
                new RecordingEmitter.PageSize(72.0, 72.0),
            ],
            recorder.Pages);
    }

    [Fact]
    public void Play_neither_culls_nor_clips_an_op_that_lies_outside_the_page()
    {
        // "The emitter performs no clipping, culling, or reordering" (FS-07 §1). A driver that
        // dropped off-page geometry would silently disagree with the golden IR the harness diffs,
        // and would be right about nothing: whether an op is visible is the rasteriser's business.
        IrFillRectOp offPage = new(new IrRect(-500.0, -500.0, 10.0, 10.0), 0xFF0000FFu);
        IrFillRectOp farRight = new(new IrRect(10_000.0, 10_000.0, 10.0, 10.0), 0x00FF00FFu);
        IrClipRectOp pinhole = new(new IrRect(0.0, 0.0, 1.0, 1.0));
        DocumentIr document = Document(
            deterministic: true,
            new IrPage(100.0, 100.0, [offPage, new IrSaveOp(), pinhole, farRight, new IrRestoreOp()]));
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, NoFonts);

        Assert.Equal<IrOp>([offPage, new IrSaveOp(), pinhole, farRight, new IrRestoreOp()], recorder.Ops);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Play_passes_the_documents_own_determinism_bit_to_BeginDoc(bool deterministic)
    {
        // FS-08 §3's IrMeta.Deterministic is the single bit for "produced in deterministic mode",
        // and FS-00 §3 R1 makes the IR the only thing an emitter sees. A second parameter here
        // would be a second answer to one question.
        DocumentIr document = Document(deterministic);
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, NoFonts);

        Assert.Equal(deterministic, recorder.Deterministic);
    }

    [Fact]
    public void Play_passes_the_metadata_and_profile_it_was_given()
    {
        DocumentIr document = Document(deterministic: true);
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.PdfA2b, NoFonts);

        Assert.Same(Meta, recorder.Meta);
        Assert.Equal(PdfProfile.PdfA2b, recorder.Profile);
    }

    [Fact]
    public void Play_returns_the_bytes_EndDoc_returned()
    {
        using RecordingEmitter recorder = new() { Document = [0x25, 0x50, 0x44, 0x46, 0x2D] };

        byte[] played = IrPlayback.Play(Document(deterministic: true), recorder, Meta, PdfProfile.Pdf17, NoFonts);

        Assert.Same(recorder.Document, played);
    }

    [Fact]
    public void Play_does_not_dispose_the_emitter_it_was_lent()
    {
        // IPdfEmitter is IDisposable because it holds the document under construction; the caller
        // that built it owns it. A driver that disposed would close the document underneath a
        // caller still holding the bytes it returned.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        Assert.Equal(0, recorder.DisposeCount);
        Assert.DoesNotContain(nameof(IDisposable.Dispose), recorder.Calls);
    }

    [Fact]
    public void Play_opens_and_closes_a_document_that_has_nothing_in_it()
    {
        using RecordingEmitter recorder = new();

        IrPlayback.Play(Document(deterministic: true), recorder, Meta, PdfProfile.Pdf17, NoFonts);

        Assert.Equal<string>([nameof(IPdfEmitter.BeginDoc), nameof(IPdfEmitter.EndDoc)], recorder.Calls);
    }

    [Fact]
    public void Play_calls_the_emitter_once_for_every_op_of_the_closed_hierarchy()
    {
        // The guard on the switch's final arm. IrOp's constructor is private protected, so no test
        // can build a tenth op to drive that arm with — the hierarchy really is closed, and the arm
        // is FS-08 §3.1's stated rule rather than a branch with a behaviour. What CAN rot is the
        // switch falling behind the table, so the table is counted by reflection and the fixture is
        // required to cover every row of it.
        Type[] concrete =
        [
            .. typeof(IrOp).Assembly
                .GetTypes()
                .Where(static type => !type.IsAbstract && typeof(IrOp).IsAssignableFrom(type))
                .OrderBy(static type => type.Name, StringComparer.Ordinal),
        ];

        Assert.Equal(9, concrete.Length);

        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();

        IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, SpecFixtures.PayloadsFor(document));

        Assert.Equal<Type>(
            concrete,
            recorder.Ops.Select(static op => op.GetType()).Distinct().OrderBy(static type => type.Name, StringComparer.Ordinal));
    }

    [Fact]
    public void Play_refuses_a_font_the_caller_supplied_no_payload_for()
    {
        // Embedding nothing would leave every text op referencing a font resource that was never
        // written, and FS-07 §7 row 4 requires every font embedded in both profiles.
        DocumentIr document = SpecFixtures.ZOrderStandard();
        using RecordingEmitter recorder = new();
        Dictionary<int, PdfFontPayload> incomplete = new() { [0] = SpecFixtures.PayloadFor(0) };

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, incomplete));

        Assert.Contains("IR font 1", thrown.Message, StringComparison.Ordinal);
        Assert.Contains("Carlito", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Play_refuses_a_null_argument_and_names_it()
    {
        DocumentIr document = Document(deterministic: true);
        using RecordingEmitter recorder = new();

        Assert.Equal(
            "document",
            Assert.Throws<ArgumentNullException>(
                () => IrPlayback.Play(null!, recorder, Meta, PdfProfile.Pdf17, NoFonts)).ParamName);
        Assert.Equal(
            "emitter",
            Assert.Throws<ArgumentNullException>(
                () => IrPlayback.Play(document, null!, Meta, PdfProfile.Pdf17, NoFonts)).ParamName);
        Assert.Equal(
            "meta",
            Assert.Throws<ArgumentNullException>(
                () => IrPlayback.Play(document, recorder, null!, PdfProfile.Pdf17, NoFonts)).ParamName);
        Assert.Equal(
            "fonts",
            Assert.Throws<ArgumentNullException>(
                () => IrPlayback.Play(document, recorder, Meta, PdfProfile.Pdf17, null!)).ParamName);
    }

    /// <summary>A minimal document with no fonts and no images, for the rules that need neither.</summary>
    /// <param name="deterministic">The <c>IrMeta.Deterministic</c> bit.</param>
    /// <param name="pages">The pages, if any.</param>
    /// <returns>The document.</returns>
    private static DocumentIr Document(bool deterministic, params IrPage[] pages) => new(
        IrJson.IrVersion,
        new IrMeta(
            "0.0.0",
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            deterministic,
            Title: null),
        [],
        [],
        pages);
}
