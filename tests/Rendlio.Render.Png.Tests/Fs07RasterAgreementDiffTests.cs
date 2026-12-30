using System.Globalization;
using System.Runtime.Versioning;
using PDFtoImage;
using Rendlio.Harness.Pipeline;
using Rendlio.Ir;
using Rendlio.Render.Pdf;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// <c>spec/fixtures/PNG/pdf-raster-agreement</c> — the pixel-diff half. FS-07's Fixtures row asks
/// for "PNG at 600 dpi vs rasterised PDF page: pixel diff below harness threshold, over a display
/// list carrying all three <c>cap</c> and all three <c>join</c> values"; this file is that
/// comparison, over the document <see cref="PdfSharpEmitter"/> writes and the surface
/// <see cref="PngRasteriser"/> draws from one and the same committed display list.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which parameter comes from where, which is the decision the fixture's README says this half
/// owed.</b> The <em>resolution</em> is FS-07's — its row says 600 dpi, and
/// <see cref="Fs07RasterAgreementFixtureTests"/> pins the page's bytes there. Everything else is
/// FS-13's, taken from the harness front rather than restated here: the grayscale derivation is
/// <see cref="PdfRaster.Luma"/> (step 2's <c>Y = round(0.299R + 0.587G + 0.114B)</c>), the window,
/// σ, K1, K2, L and stride are <see cref="SsimParameters"/>, the measurement is
/// <see cref="Ssim.Compute(ReadOnlySpan{byte}, ReadOnlySpan{byte}, int, int, CancellationToken)"/>,
/// the pairing and the white pad are <see cref="RasterPairing.Pair"/>, and the threshold is
/// <see cref="RubricThresholds.SsimFloor"/>. Step 2's own 150 dpi
/// (<see cref="RasterConstants.Dpi"/>) is the corpus pipeline's resolution and is deliberately not
/// this one — <see cref="The_resolution_is_FS_07s_and_every_other_parameter_is_the_harness_fronts"/>
/// asserts the split rather than leaving it to this comment. Reading the row as "PNG at 600, PDF at
/// step 2's 150" cannot be executed at all: SSIM needs two planes of one extent, and step 2's rule
/// <em>pads</em> rather than resamples, so a 600 × 450 raster white-padded into 2400 × 1800 would
/// be compared against a page it does not overlap.
/// </para>
/// <para>
/// <b>No tolerance is written in this file.</b> There is one comparison and its right-hand side is
/// the harness's floor, reached through the constant. A number invented here to stand in for a
/// threshold, or the harness's number copied in and then adjusted until the page passed, would each
/// be the silent approximation FS-00 §10 forbids in the one place this fixture exists to make loud.
/// </para>
/// <para>
/// <b>The SSIM is not pinned, and that is deliberate.</b> Two independent rasterisers antialias
/// differently, so the mean is a number about this pdfium build against this Skia build and nothing
/// outside the repository specifies it. What FS-07's row states is a floor, so a floor is what is
/// asserted; the byte-level change detection this page needs is
/// <see cref="Fs07RasterAgreementFixtureTests"/>'s pinned digest table, one platform at a time.
/// </para>
/// <para>
/// <b>What a green here does NOT cover: the run's glyph shapes.</b> This fixture carries no FS-06
/// §11.6 handoff — <c>PDF/min-text</c> and <c>PDF/a2b-notdef-tofu</c> are the two that do — so the
/// vector side embeds the synthesised stand-in its own suite plays, whose font program is four bytes
/// and describes no outline. pdfium therefore draws the run from a substitute face while the raster
/// side draws Carlito, and the text band is where nearly all of the page's disagreement sits:
/// measured on win-x64, the whole page scores <b>0.990447</b>, the same page with the <c>text</c> op
/// dropped scores <b>0.999275</b>, and the run's own band scores <b>0.893959</b>. The page clears
/// the floor either way, which is why the row's claim is assertable today — but the margin is the
/// strokes' and not the glyphs'. Closing it needs a real subset committed beside this fixture, the
/// way <c>tests/Rendlio.Text.Tests/MinTextRecipe.cs</c> produces <c>PDF/min-text</c>'s, which is an
/// FS-06 change and is filed as a follow-up to RE-976;
/// <see cref="The_strokes_clips_and_fills_agree_with_the_text_run_taken_out"/> is the assertion that
/// measures the row's stated subject — the strokes, the dashes, the nested clip and the alpha
/// composite — without the confound.
/// </para>
/// <para>
/// <b>And what a green does not cover on the stroke side: an individual <c>cap</c> or <c>join</c>
/// value.</b> A mean over 4 278 100 windows cannot see a difference of a few dozen antialiased
/// pixels — a <c>bevel</c> drawn as a <c>miter</c> moves it 6 × 10⁻⁸ — so the six values are
/// covered by <see cref="Fs07RasterAgreementFixtureTests"/>'s byte-exact digest and its cap probes,
/// not by this file. <see cref="The_diff_cannot_resolve_a_join_and_the_page_geometry_is_why"/>
/// measures the admission and pins the geometry behind it.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("macos")]
public sealed class Fs07RasterAgreementDiffTests
{
    /// <summary>FS-07's row for this fixture: the resolution both sides are taken at.</summary>
    private const int RowDpi = 600;

    /// <summary>The page the README describes, in points.</summary>
    private const double WidthPt = 288.0;

    private const double HeightPt = 216.0;

    /// <summary>The em the run is set at, and the face's design units — the README's Provenance.</summary>
    private const double SizePt = 32.0;

    private const ushort UnitsPerEm = 2048;

    /// <summary>FS-07 §9's <c>Creator</c>, and its <c>Producer</c> at the fixtures' pinned 0.0.0.</summary>
    private const string Creator = "Rendlio Sheets";

    private const string Producer = "Rendlio Sheets 0.0.0";

    /// <summary>
    /// The committed page through both back-ends, measured once. Emitting and rasterising a
    /// 2400 × 1800 pair costs seconds, and three rows ask about the same pair.
    /// </summary>
    private static readonly Lazy<Measured> WholePage = new(static () => Measure(Page()));

    /// <summary>The same page with its one <c>text</c> op dropped.</summary>
    private static readonly Lazy<Measured> WithoutText = new(static () => Measure(TextFree()));

    /// <summary>
    /// FS-07's Fixtures row, whole: the two back-ends' rasters of one display list, diffed at the
    /// harness threshold.
    /// </summary>
    [Fact]
    public void The_two_back_ends_draw_the_same_page_below_the_harness_threshold()
    {
        Measured measured = WholePage.Value;

        Assert.True(
            measured.Ssim.Mean >= RubricThresholds.SsimFloor,
            Because("the committed page", measured));
    }

    /// <summary>
    /// The row's stated subject on its own: all three <c>cap</c> and all three <c>join</c> values,
    /// the two dashed strokes and the solid one, the <c>line</c> op, the even-odd fill, the nested
    /// clip and the translucent band — with the one op whose vector side is a stand-in font removed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the row's claim measured where it is unambiguous: everything FS-07's Fixtures row
    /// names by name is on this page, and nothing on it depends on a subset that was never
    /// produced, so the two back-ends are compared with no glyph in the way of them.
    /// </para>
    /// <para>
    /// <b>What it does not do is resolve an individual <c>cap</c> or <c>join</c> value, and the
    /// digest and not this row is what covers those.</b> This is a mean over 4 278 100 windows, so
    /// a difference confined to a few dozen pixels is averaged away long before it reaches the
    /// floor: measured on win-x64, swapping stroke 3's <c>bevel</c> for a <c>miter</c> moves this
    /// number by <b>6 × 10⁻⁸</b>, and the largest single-value regression of any kind on this page
    /// — dropping stroke 1's dash — moves it 0.006160 against the 0.029275 of headroom the floor
    /// leaves. Only erasing every stroke on the page (0.969406) crosses it. So this row is a
    /// whole-page agreement check between two independent rasterisers, which is what FS-07's row
    /// asks of it; the per-value change detection is
    /// <see cref="Fs07RasterAgreementFixtureTests"/>'s byte-exact digest, which is sensitive to a
    /// single antialiased pixel and was measured red on exactly this mutation.
    /// <see cref="The_diff_cannot_resolve_a_join_and_the_page_geometry_is_why"/> pins the
    /// admission rather than leaving it to this comment.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_strokes_clips_and_fills_agree_with_the_text_run_taken_out()
    {
        Measured measured = WithoutText.Value;

        Assert.True(
            measured.Ssim.Mean >= RubricThresholds.SsimFloor,
            Because("the page without its text run", measured));

        // The text op is the only difference between the two pages, so the run has to be gone and
        // the rest has to still be there — otherwise this row would be measuring a blank page
        // against a blank page, which clears any floor.
        Assert.Empty(TextFree().Ops.OfType<IrTextOp>());
        Assert.Equal(Page().Ops.Count - 1, TextFree().Ops.Count);
    }

    /// <summary>
    /// The admission the row above makes: this diff cannot resolve a <c>join</c>, and the page's
    /// own geometry is the reason. Measured, not reasoned.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pinned for the same reason the miter <em>limit</em>'s admission is pinned in the fixture's
    /// README: a corrected sentence with nothing holding it drifts back the way the wrong one
    /// arrived. The claim that this row covers "the six <c>cap</c>/<c>join</c> values" was in both
    /// this file's remarks and the README's state table, and it was false of the diff — true only
    /// of the digest, which is byte-exact.
    /// </para>
    /// <para>
    /// <b>Why the page cannot show it.</b> Both dashed strokes put their sharp vertex inside a
    /// dash gap, so the join there is never drawn at all; the only vertex that <em>is</em> drawn on
    /// them is the <c>L</c>→<c>C</c> one, which turns under 4°, and at a 4 pt half-width a miter
    /// tip there stands about 0.002 pt clear of the bevel chord — a fortieth of a pixel at 600 dpi.
    /// The solid stroke draws both of its vertices and moves the mean 0.000041, which is three
    /// orders below the floor's headroom. So a rasteriser that swapped every join on this page
    /// would still clear FS-13 §3 step 4's floor, and it is the digest that reds.
    /// </para>
    /// <para>
    /// If a later change gives this page a join the diff <em>can</em> see, this row fails and the
    /// README's third <c>Not covered</c> row has become stale — that is the intended signal, not a
    /// regression.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_diff_cannot_resolve_a_join_and_the_page_geometry_is_why()
    {
        IrPage free = TextFree();
        IrStrokePathOp dashed = free.Ops.OfType<IrStrokePathOp>().Last();

        Assert.Equal(IrLineJoin.Bevel, dashed.Join);
        Assert.NotNull(dashed.Dash);

        // The measurement. The vector side draws the same page with the one join value replaced;
        // the raster side is untouched, so this is exactly "one back-end started drawing a bevel as
        // a miter". The emitted documents differ — the operand is written, and the vector suite
        // asserts that separately — and the mean does not move at all.
        IrPage swapped = new(
            free.WidthPt,
            free.HeightPt,
            [.. free.Ops.Select(op => ReferenceEquals(op, dashed) ? dashed with { Join = IrLineJoin.Miter } : op)]);

        Assert.NotEqual(Pdf(free), Pdf(swapped));

        // The control is the unregressed pair, which is exactly what WithoutText already holds:
        // Measure(page) IS Measure(page, page), and two emissions of one display list are
        // byte-identical under FS-07 §8. Reading the cache rather than re-measuring saves this row
        // a second 2400 x 1800 emit-and-rasterise round trip.
        double? control = WithoutText.Value.Ssim.Mean;
        double? regressed = Measure(swapped, free).Ssim.Mean;

        // Not bit-identical — a handful of antialiased pixels do move — but smaller than the sixth
        // decimal, where the floor's headroom is 0.029275. A threshold cannot be set to see this
        // without being set below the noise between two independent rasterisers.
        Assert.NotNull(control);
        Assert.NotNull(regressed);
        Assert.InRange(Math.Abs(control!.Value - regressed!.Value), 0.0, 1e-6);

        // And the geometry that makes it so: the sharp vertex falls in an off-span of the dash, and
        // the vertex that is drawn is flat enough that all three joins are the same picture.
        double on = dashed.Dash![0];
        double cycle = on + dashed.Dash[1];
        double[] vertices = [.. Vertices(dashed.Path)];

        Assert.Equal(2, vertices.Length);
        Assert.True(vertices[0] % cycle >= on, "the sharp vertex is drawn, so this page can show a join after all.");
        Assert.True(vertices[1] % cycle < on, "neither vertex is drawn, so the reason recorded here is the wrong one.");
        Assert.InRange(TurnDegrees(dashed.Path), 0.0, 4.0);
    }

    /// <summary>
    /// The two rasters are one page of the same paper, paired and padded by FS-13 §3 step 2's own
    /// rule rather than by an extent negotiated here.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The media boxes agree and the pixel counts do not.</b> pdfium reports the emitted page as
    /// 288 × 216 pt — <see cref="MediaBoxDelta"/> is zero against the raster side's own paper — and
    /// still hands back 2400 × 1799 px where 216 pt at 600 dpi is 1800 exactly. That is the
    /// renderer's pixel count, not a wrong <c>/MediaBox</c>: the delta is what would carry an
    /// emitter defect, and it is zero, so nothing in either emitter needs changing for the two to
    /// agree. FS-13 §3 step 2 pads the shorter raster bottom/right with white, which is what
    /// <see cref="RasterPairing.Pair"/> does and why the rows above compare planes of one extent.
    /// </para>
    /// <para>
    /// Asserted rather than assumed, because the pad is only harmless while it is one row of a
    /// margin the page does not draw in. A pad that grew — a renderer that started scaling, or an
    /// emitter that wrote the box in the wrong unit — would quietly move white over ink and
    /// <em>lift</em> the SSIM instead of lowering it.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_pair_is_one_page_of_the_same_paper_padded_by_the_harness_rule()
    {
        Measured measured = WholePage.Value;

        Assert.True(measured.Pair.Delta.IsZero, "the two documents describe different paper: " + measured.Pair.Delta);
        Assert.Equal(WidthPt, measured.Pair.Oracle.WidthPt);
        Assert.Equal(HeightPt, measured.Pair.Oracle.HeightPt);

        // One extent after the pad, and it is the raster side's own — the pad only ever grows a
        // page, so the common extent is the exact number of pixels 288 x 216 pt is at 600 dpi.
        Assert.Equal(Px(WidthPt), measured.Width);
        Assert.Equal(Px(HeightPt), measured.Height);

        // At most one row and one column of pad, so the white the harness adds cannot cover ink.
        Assert.InRange(measured.Height - measured.VectorHeightPx, 0, 1);
        Assert.InRange(measured.Width - measured.VectorWidthPx, 0, 1);
    }

    /// <summary>
    /// The resolution is FS-07's and every other parameter is the harness front's — the
    /// reconciliation the fixture's README says this half owed, checked rather than described.
    /// </summary>
    [Fact]
    public void The_resolution_is_FS_07s_and_every_other_parameter_is_the_harness_fronts()
    {
        // FS-07's row states 600 and the pinned page is taken there.
        Assert.Equal(600, RowDpi);

        // FS-13 §3 step 2 states 150, and it is the corpus pipeline's resolution rather than this
        // fixture's. The two being different is the whole reconciliation: a reader who finds one
        // number in the FS and another in this file should find the disagreement asserted.
        Assert.Equal(150, RasterConstants.Dpi);
        Assert.NotEqual(RasterConstants.Dpi, RowDpi);

        // The README quotes the threshold out of FS-13 §3 step 4. It is quoted in prose there and
        // consumed as a constant here, so the two are held together rather than left to drift.
        Assert.Contains(
            RubricThresholds.SsimFloor.ToString("F4", CultureInfo.InvariantCulture),
            Readme(),
            StringComparison.Ordinal);

        // And the README says which resolution this half took, and that it is not step 2's.
        Assert.Contains("600 dpi", Readme(), StringComparison.Ordinal);
        Assert.Contains("150 dpi", Readme(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The distance along a polyline-and-curve path at which each interior vertex sits, in points.
    /// </summary>
    /// <param name="path">The path, in the FS-08 §3.1 subset this fixture uses.</param>
    /// <returns>One arc length per vertex after the first, in order.</returns>
    /// <remarks>
    /// The two segment lengths this page needs are straight, so the walk is exact rather than
    /// flattened: every vertex before the one cubic is reached over <c>L</c> segments only.
    /// </remarks>
    private static IEnumerable<double> Vertices(IReadOnlyList<IrPathSeg> path)
    {
        double x = path[0].Args[0];
        double y = path[0].Args[1];
        double walked = 0.0;

        foreach (IrPathSeg seg in path.Skip(1).Where(static seg => seg.Cmd == 'L'))
        {
            walked += Math.Sqrt(((seg.Args[0] - x) * (seg.Args[0] - x)) + ((seg.Args[1] - y) * (seg.Args[1] - y)));
            x = seg.Args[0];
            y = seg.Args[1];

            yield return walked;
        }
    }

    /// <summary>The turn, in degrees, at the join between the last <c>L</c> and the cubic.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The angle between the incoming direction and the outgoing tangent.</returns>
    private static double TurnDegrees(IReadOnlyList<IrPathSeg> path)
    {
        IrPathSeg curve = path.Last(static seg => seg.Cmd == 'C');
        IrPathSeg vertex = path.Last(static seg => seg.Cmd == 'L');
        IrPathSeg before = path[path.ToList().IndexOf(vertex) - 1];

        double incoming = Math.Atan2(vertex.Args[1] - before.Args[1], vertex.Args[0] - before.Args[0]);
        double outgoing = Math.Atan2(curve.Args[1] - vertex.Args[1], curve.Args[0] - vertex.Args[0]);

        return Math.Abs((outgoing - incoming) * 180.0 / Math.PI);
    }

    /// <summary>Both back-ends over one page, paired and padded by the harness, then measured.</summary>
    /// <param name="page">The display list.</param>
    /// <returns>The pair and its SSIM.</returns>
    private static Measured Measure(IrPage page) => Measure(page, page);

    /// <summary>
    /// The two back-ends over two display lists, so that one side can be given a deliberately
    /// regressed page and the diff's sensitivity to that regression measured.
    /// </summary>
    /// <param name="vectorPage">The page the PDF emitter plays.</param>
    /// <param name="rasterPage">The page FS-07 §10's rasteriser draws.</param>
    /// <returns>The pair and its SSIM.</returns>
    private static Measured Measure(IrPage vectorPage, IrPage rasterPage)
    {
        RasterPage vector = Rasterise(Pdf(vectorPage));
        RasterPage raster = Draw(rasterPage);

        RasterPagePair pair = Assert.Single(RasterPairing.Pair(
            new RasterDocument([vector]),
            new RasterDocument([raster])));

        int width = Math.Max(vector.WidthPx, raster.WidthPx);
        int height = Math.Max(vector.HeightPx, raster.HeightPx);

        return new Measured(
            pair,
            Ssim.Compute(pair.Oracle.Gray.Span, pair.Candidate.Gray.Span, width, height),
            width,
            height,
            vector.WidthPx,
            vector.HeightPx);
    }

    /// <summary>FS-13 §3 step 2's renderer over the emitted document, at FS-07's resolution.</summary>
    /// <param name="pdf">The document.</param>
    /// <returns>The page as step 2's two planes.</returns>
    /// <remarks>
    /// <see cref="PdfRaster.Options"/> <c>with</c> one property replaced, rather than a fresh
    /// <c>RenderOptions</c>: every choice step 2 made — and the ones it deliberately left at the
    /// renderer's own default — is inherited, and the single value FS-07 states is the single value
    /// that differs. Read back through <see cref="PdfRaster.DecodePng"/> so both sides of the diff
    /// reach their planes by the one route whose byte order is stated by the request instead of
    /// inherited from the Skia build.
    /// </remarks>
    private static RasterPage Rasterise(byte[] pdf)
    {
        // The media box as pdfium reports it, which is what PdfRaster carries on a RasterPage and is
        // the half of the pair MediaBoxDelta is a delta of. Read from the renderer rather than
        // computed back out of the pixel count, because the pixel count is exactly what disagrees:
        // 216 pt at 600 dpi is 1800 and pdfium hands back 1799, so a media box inferred from 1799
        // would report the pair as different paper and hide the emitter defect the delta exists to
        // show.
        System.Drawing.SizeF box = Conversion.GetPageSizes(pdf)[0];

        using var stream = new MemoryStream();
        Conversion.SavePng(stream, pdf, 0, password: null, PdfRaster.Options with { Dpi = RowDpi });

        return Planes(stream.ToArray(), box.Width, box.Height);
    }

    /// <summary>FS-07 §10's rasteriser over the same page, at the same resolution.</summary>
    /// <param name="page">The display list.</param>
    /// <returns>The page as step 2's two planes.</returns>
    /// <remarks>
    /// The media box is the display list's own <c>widthPt</c>/<c>heightPt</c> — the raster side has
    /// no document to read one out of, and FS-07 §10 rasterises the same page the vector side
    /// emitted from. So the delta the pairing reports is the emitted <c>/MediaBox</c> against the
    /// page it was written from, which is the comparison worth making.
    /// </remarks>
    private static RasterPage Draw(IrPage page)
    {
        using SKSurface surface = PngRasteriser.RasterisePage(page, RowDpi, new CarlitoFaceSource());

        return Planes(PngEncoding.Encode(surface), page.WidthPt, page.HeightPt);
    }

    /// <summary>One PNG as step 2's two planes: the 24-bit read, and the grayscale derived from it.</summary>
    /// <param name="png">The encoded page.</param>
    /// <param name="widthPt">The page's media-box width.</param>
    /// <param name="heightPt">Its media-box height.</param>
    /// <returns>The page.</returns>
    private static RasterPage Planes(byte[] png, double widthPt, double heightPt)
    {
        using SKBitmap decoded = SKBitmap.Decode(png)
            ?? throw new InvalidOperationException("a page of this diff would not decode.");

        ReadOnlyMemory<byte> rgb = PdfRaster.DecodePng(png, SKColorType.Rgb888x);

        return new RasterPage(decoded.Width, decoded.Height, widthPt, heightPt, rgb, PdfRaster.Luma(rgb));
    }

    /// <summary>Plays one page of the fixture through the shipped PDF emitter.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The document bytes.</returns>
    private static byte[] Pdf(IrPage page)
    {
        DocumentIr document = SpecFixtures.RasterAgreementInputDocument() with { Pages = [page] };
        using var emitter = new PdfSharpEmitter(document);

        return IrPlayback.Play(document, emitter, Meta(document), PdfProfile.Pdf17, Handoff(document));
    }

    /// <summary>FS-07 §8.1/§9's deterministic metadata, as every emitter fixture is played with.</summary>
    /// <param name="document">The display list.</param>
    /// <returns>The metadata.</returns>
    /// <remarks>
    /// Spelled here rather than borrowed from <c>tests/Rendlio.Render.Pdf.Tests/PdfEmission.cs</c>:
    /// that is another assembly's internal helper, and what this file needs of it is a deterministic
    /// instant and a document id derived from the fixture's own <c>meta.sourceSha256</c>. Nothing
    /// here reads the metadata back — a rasteriser does not — so the values only have to be the
    /// fixed ones FS-07 §8 requires of a deterministic run.
    /// </remarks>
    private static PdfDocMeta Meta(DocumentIr document) => new(
        document.Meta.Title,
        Producer,
        Creator,
        PdfDates.DeterministicInstant,
        PdfDates.DeterministicInstant,
        Convert.FromHexString(document.Meta.SourceSha256)[..PdfDocMeta.DocumentIdLength]);

    /// <summary>
    /// The fixture's synthesised FS-06 §11.6 handoff — the one its vector suite plays, gid for gid.
    /// </summary>
    /// <param name="document">The display list.</param>
    /// <returns>The payload lookup <c>Rendlio.Engine</c> would wire.</returns>
    /// <remarks>
    /// The same handoff <c>tests/Rendlio.Render.Pdf.Tests/PdfRasterAgreementFixtureTests</c> builds
    /// at its factor 1.0: the gid → advance map is the face's own metric, and the subset bytes are
    /// the four-byte stand-in that suite labels as one. That is what makes the text band the weak
    /// part of this diff, and it is the fixture's input rather than a choice made here — see the
    /// type's remarks. A page with no <c>text</c> op still gets it, because
    /// <see cref="IrPlayback.Play"/> embeds every font the document declares.
    /// </remarks>
    private static Dictionary<int, PdfFontPayload> Handoff(DocumentIr document)
    {
        IrTextOp run = Assert.Single(Page().Ops.OfType<IrTextOp>());
        var advances = new SortedDictionary<ushort, ushort> { [0] = 1 };
        var unicode = new SortedDictionary<ushort, string>();

        for (int k = 0; k < run.Glyphs.Count; k++)
        {
            ushort gid = run.Glyphs[k].Gid;
            advances[gid] = (ushort)Math.Round(run.Glyphs[k].AdvPt * UnitsPerEm / SizePt);
            unicode[gid] = run.Unicode[k].ToString(CultureInfo.InvariantCulture);
        }

        return document.Fonts.ToDictionary(
            static font => font.Id,
            font => new PdfFontPayload(
                new byte[] { 0x00, 0x01, 0x00, 0x00 },
                "AGREEM",
                [.. advances.Keys],
                unicode,
                advances,
                UnitsPerEm,
                (ushort)(advances.Keys.Max() + 1),
                SyntheticStyle.None,
                new FontDescriptorFacts(false, 0, 0, 1, 1, 0.0, 1, 0, 1, 1)));
    }

    /// <summary>The committed page.</summary>
    /// <returns>Its one page.</returns>
    private static IrPage Page() => Assert.Single(SpecFixtures.RasterAgreementInputDocument().Pages);

    /// <summary>The committed page with its one <c>text</c> op dropped, and nothing else changed.</summary>
    /// <returns>The page.</returns>
    private static IrPage TextFree()
    {
        IrPage page = Page();

        return new IrPage(
            page.WidthPt,
            page.HeightPt,
            [.. page.Ops.Where(static op => op is not IrTextOp)]);
    }

    /// <summary>A length in points as a pixel count at the row's resolution.</summary>
    /// <param name="valuePt">The length.</param>
    /// <returns>The count.</returns>
    private static int Px(double valuePt) => (int)Math.Round(valuePt * RowDpi / 72.0);

    /// <summary>The fixture's README, as committed.</summary>
    /// <returns>Its text.</returns>
    private static string Readme() =>
        SpecFixtures.ReadRepositoryText("spec/fixtures/" + SpecFixtures.RasterAgreementReadme);

    /// <summary>The failure text for a page that did not clear the floor.</summary>
    /// <param name="what">Which page was measured.</param>
    /// <param name="measured">The measurement.</param>
    /// <returns>The message.</returns>
    private static string Because(string what, Measured measured)
    {
        string mean = measured.Ssim.Mean?.ToString("F6", CultureInfo.InvariantCulture) ?? "no window";

        return FormattableString.Invariant(
            $"the PDF and PNG back-ends disagree on {what}: SSIM {mean} over {measured.Ssim.Windows} windows of a {measured.Width} x {measured.Height} px pair, below FS-13 §3 step 4's floor of {RubricThresholds.SsimFloor}.");
    }

    /// <summary>One page through both back-ends, paired, padded and measured.</summary>
    /// <param name="Pair">The paired page, as FS-13 §3 step 2 leaves it.</param>
    /// <param name="Ssim">Its global SSIM.</param>
    /// <param name="Width">The pair's common pixel width.</param>
    /// <param name="Height">Its common pixel height.</param>
    /// <param name="VectorWidthPx">The rasterised PDF's own width, before the pad.</param>
    /// <param name="VectorHeightPx">Its own height, before the pad.</param>
    private sealed record Measured(
        RasterPagePair Pair,
        SsimMeasurement Ssim,
        int Width,
        int Height,
        int VectorWidthPx,
        int VectorHeightPx);
}
