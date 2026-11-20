using System.Buffers.Binary;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Render.Png;
using Rendlio.Render.Png.Tests;
using Rendlio.Report;
using Rendlio.Text;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/PNG/workbook-to-png</c>: a workbook's bytes to one PNG per printed page through
/// <see cref="ConversionEngine.Convert"/>, with no CLI involved — FS-00 §3's pipeline end to end for
/// FS-10 §2's second <c>--format</c> value.
/// </summary>
/// <remarks>
/// <para>
/// Every assertion here is over the <em>files that were written</em> or the <em>sealed report</em>,
/// never over a surface the pipeline handed back on the way: the point of this fixture is that the
/// stages compose and that FS-12 §10's scope promotes the set or none of it, and a test reading the
/// intermediate would pass over a composition that dropped a page. The files are read with
/// <see cref="PngChunks"/> — the tree's own walker, compiled in from
/// <c>tests/Rendlio.Render.Png.Tests</c> rather than written a second time.
/// </para>
/// <para>
/// The fixture's README carries the intent, the provenance and the numbers; this file is what makes
/// each of them falsifiable.
/// </para>
/// </remarks>
public sealed class WorkbookToPngFixtureTests
{
    /// <summary>The fixture this suite converts.</summary>
    private const string Fixture = "PNG/workbook-to-png";

    /// <summary>The fixture whose bytes it is a copy of.</summary>
    private const string Source = "LAY/paper-orientation";

    /// <summary>
    /// The engine version the digests below were measured at, and the one thing about them a reader
    /// would not guess.
    /// </summary>
    /// <remarks>
    /// It is here for the reason <c>WorkbookToPdfFixtureTests</c> gives, and it holds for a weaker
    /// reason on this side: FS-07 §10.3 puts no producer string and no timestamp into a PNG, so a
    /// release bump moves nothing in these files unless it also moves the geometry. The precondition
    /// is kept anyway, because the day it <em>does</em> move — a layout change riding a release —
    /// the failure should name the release rather than leave eight hex constants to be diagnosed.
    /// </remarks>
    private const string MeasuredEngineVersion = "1.0.0";

    /// <summary>The resolution the pinned digests were measured at — FS-07 §10.1's lower bound.</summary>
    /// <remarks>
    /// 96 rather than FS-10 §2's default 150, because the four pages are whole ISO and US sheets and
    /// this is the smallest raster that still exercises the formula's ceiling on both axes; the
    /// files stay small enough that a digest mismatch is cheap to reproduce by hand.
    /// </remarks>
    private const int Dpi = PngGeometry.MinimumDpi;

    /// <summary>
    /// The names FS-07 §10.4's default pattern gives this document's four pages, and the SHA-256 of
    /// each file. <b>One table, both platforms</b> — the Windows run and the Ubuntu run assert
    /// against these same constants, never against each other.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not an oracle: nothing outside this repository knows what SkiaSharp 3.119.0 should rasterise
    /// this workbook to. They are change detectors for exactly what FS-07 §8 forbids — bytes moving
    /// without a commit, and bytes that depend on the platform — and this fixture is the first place
    /// that claim is made over a whole <em>conversion</em> rather than over a hand-authored display
    /// list. <c>PNG/text-placement</c> is the pattern and the precedent.
    /// </para>
    /// </remarks>
    private static readonly (string Name, string Sha256)[] Pinned =
    [
        ("input-1.png", "dd425867b78a07a222bd4e9f65f8bff904bf063c13b2b5d7f827687d5058de9d"),
        ("input-2.png", "20ded2b16f6c5a1ae968827d13e29726e72a4a7e1840540945896238a0d9b967"),
        ("input-3.png", "38a854d255cb854ee4a0c71cc7142e325974d0d30838c75cd213bb7ffc7e3051"),
        ("input-4.png", "6d0dd3d94ce7133e7d16f6b54ef3aff4bddd66bc6c0b0620223b03eda86e89e9"),
    ];

    [Fact]
    public void The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is()
    {
        // spec/excel-verdicts.json carries this workbook's hash and evidence by pointing at
        // LAY/paper-orientation's row, because they are the same file. Regenerating either one
        // therefore reds this named test rather than letting that hash go stale — the arrangement
        // PNG/cli-pages introduced and PDF/workbook-to-pdf copied.
        byte[] here = File.ReadAllBytes(InputPath);
        byte[] source = File.ReadAllBytes(Path.Combine(RepoPaths.Fixture(Source), "input.xlsx"));

        here.ShouldBe(source);
    }

    [Fact]
    public void A_workbook_becomes_one_png_per_printed_page_with_no_cli_involved()
    {
        using PngRunResult run = Run();

        run.Outcome.Failure.ShouldBeNull();

        // The directory holds the set and nothing else: no stray temp file, no document under some
        // other name. FS-12 §10.1 writes each page's `.rendlio-partial` beside its final name, so a
        // commit that had promoted only part of the set would show up here as a short list, and one
        // that had left a temp behind would show up as a long one.
        run.Output.FileNames().ShouldBe([.. Pinned.Select(static page => page.Name)]);
        run.Outcome.Outputs.ShouldBe([.. Pinned.Select(page => run.Output.PathTo(page.Name))]);

        foreach ((string name, _) in Pinned)
        {
            PngChunks.Read(run.Bytes(name))[0].Type.ShouldBe(
                "IHDR",
                $"{name} is not a PNG the tree's own chunk walker accepts.");
        }
    }

    [Fact]
    public void Every_page_is_rasterised_at_FS_07_10_1s_dimensions_for_its_own_page_size()
    {
        // The fixture's four sheets carry four different page setups (FS-03 §5.1/§5.2), so the four
        // files have four different pixel sizes and a rasteriser that sized every page from the
        // first one would fail here rather than in a digest. Derived from the emitted IR through
        // PngGeometry rather than transcribed: what is pinned is that the file's IHDR is the
        // formula's answer for THAT page, not that two numbers in this file still agree.
        using PngRunResult run = Run(emitIr: true);

        DocumentIr ir = run.EmittedIr();
        ir.Pages.Count.ShouldBe(Pinned.Length);

        for (int page = 0; page < Pinned.Length; page++)
        {
            (int width, int height) = HeaderOf(run.Bytes(Pinned[page].Name));

            width.ShouldBe(
                PngGeometry.PixelWidthOf(ir.Pages[page], Dpi),
                $"{Pinned[page].Name} is FS-07 §10.1's ceil(widthPt × dpi / 72) for its page.");
            height.ShouldBe(
                PngGeometry.PixelHeightOf(ir.Pages[page], Dpi),
                $"{Pinned[page].Name} is FS-07 §10.1's ceil(heightPt × dpi / 72) for its page.");
        }

        // Non-vacuity: four identical sizes would satisfy every assertion above while proving
        // nothing about which page each file describes.
        Pinned.Select((page, index) => HeaderOf(run.Bytes(page.Name))).Distinct().Count()
            .ShouldBeGreaterThan(
                1,
                "the fixture's whole point is four page setups; if every raster is the same size, "
                + "the loop above compares each page with itself.");
    }

    [Fact]
    public void Two_deterministic_runs_write_the_same_bytes_page_for_page()
    {
        // FS-07 §8's acceptance over the raster arm: two runs of one workbook under one set of
        // options. A subset tag cannot move these — a PNG carries no font — so what a difference
        // here would mean is a coordinate, a colour or an encoder setting that varied between runs.
        using PngRunResult first = Run();
        using PngRunResult second = Run();

        foreach ((string name, _) in Pinned)
        {
            second.Bytes(name).ShouldBe(first.Bytes(name), $"{name} differs between two runs.");
        }
    }

    [Fact]
    public void Each_page_hashes_to_one_constant_on_every_platform()
    {
        RequireMeasuredVersion();

        using PngRunResult run = Run();

        foreach ((string name, string expected) in Pinned)
        {
            Digest(run.Bytes(name)).ShouldBe(
                expected,
                $"FS-07 §8 cross-compares a deterministic emission between linux-x64 and win-x64, "
                + $"and this fixture is that comparison for a whole conversion: {name} is asserted "
                + "against this same constant by the Windows run and by the Ubuntu run.");
        }
    }

    [Fact]
    public void Every_page_needs_FS_07_11s_face_lookup_and_the_run_supplied_one()
    {
        // The seam this arm exists to wire, and the control that keeps the claim from being
        // decorative. Every page of this workbook carries `text` ops — three inline-string cells per
        // sheet — and PngRasteriser's seamless overload refuses one rather than drawing it in some
        // other face. So a completed run IS the evidence that ResolverFaceSource was supplied: the
        // conversion above cannot have taken the other overload and still written four files.
        using PngRunResult run = Run(emitIr: true);

        DocumentIr ir = run.EmittedIr();
        foreach (IrPage page in ir.Pages)
        {
            page.Ops.OfType<IrTextOp>().ShouldNotBeEmpty(
                "if this page had no text op the conversion would prove nothing about FS-07 §11's "
                + "lookup, because the rasteriser only reaches it for a text op.");

            Should.Throw<NotSupportedException>(() => PngRasteriser.RasterisePage(page, Dpi))
                .Message.ShouldNotBeNullOrEmpty();
        }

        // And the ids those ops carry are the ones the resolver assigned, which is what the seam
        // translates: FS-08 §3 makes fonts[] dense and 0-based, so an op naming an id outside it
        // would be a document the lookup could not answer at all.
        ir.Fonts.ShouldNotBeEmpty();
        foreach (IrTextOp text in ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>())
        {
            text.FontId.ShouldBeInRange(0, ir.Fonts.Count - 1);
        }
    }

    [Fact]
    public void The_face_source_hands_back_the_resolvers_own_bytes_and_refuses_an_id_it_has_not_assigned()
    {
        // FS-07 §11's accessor, at the seam rather than through a conversion: FaceBytes(id) is
        // FontResolver.GetFace(id).FontBytes and nothing else — never a subset (that is FS-06 §11.6
        // and the PDF path's) and never a substitute face for an id nobody assigned.
        var report = new ReportBuilder(EngineWarnings.Messages);
        var fonts = new FontResolver(new FontResolverOptions(), report);

        ResolvedFont resolved = fonts.Resolve(
            new FontKey("Carlito", Bold: false, Italic: false),
            ReportLocation.ForObject(null, "xl/styles.xml"));

        var faces = new ResolverFaceSource(fonts);
        faces.FaceBytes(resolved.IrFontId).ToArray().ShouldBe(resolved.FontBytes);

        Should.Throw<ArgumentOutOfRangeException>(() => faces.FaceBytes(resolved.IrFontId + 1));
    }

    [Fact]
    public void No_page_carries_a_tEXt_or_a_tIME_chunk()
    {
        // FS-07 §10.3's third clause, at the end of the pipeline rather than at the encoder. A
        // `tIME` chunk is a clock read (FS-00 §3 R4) and a `tEXt` chunk is where a producer string
        // would land; neither may arrive by the engine handing the encoder something it did not
        // have before. Walked rather than searched for, because a four-letter type occurs inside
        // compressed IDAT data by chance.
        using PngRunResult run = Run();

        foreach ((string name, _) in Pinned)
        {
            IReadOnlyList<string> types = PngChunks.TypesOf(run.Bytes(name));

            types.ShouldNotContain("tEXt", $"{name} carries a tEXt chunk.");
            types.ShouldNotContain("tIME", $"{name} carries a tIME chunk.");
        }
    }

    [Fact]
    public void A_pages_selection_writes_only_those_pages_and_keeps_the_documents_numbering()
    {
        // FS-07 OPEN-20's documented fallback, and the assertion that makes it a rule rather than a
        // sentence: `{page}` is the page's number in the DOCUMENT, so the two files this run writes
        // are named 2 and 4 — the pages a reader would look for — and are byte-identical to pages 2
        // and 4 of the whole run. The other reading would name them 1 and 2.
        using PngRunResult all = Run();
        using PngRunResult narrowed = Run(pages: "2,4");

        narrowed.Output.FileNames().ShouldBe(["input-2.png", "input-4.png"]);
        narrowed.Bytes("input-2.png").ShouldBe(all.Bytes("input-2.png"));
        narrowed.Bytes("input-4.png").ShouldBe(all.Bytes("input-4.png"));

        // FS-09 §2's pages.count is the other number — how many files this run wrote — which is the
        // cost FS-10 OPEN-10's cell already records for `sheets[].printed` and FS-07 OPEN-20 records
        // for this pair.
        narrowed.Report.PageCount.ShouldBe(2);
        narrowed.Report.Sheets.Count(static sheet => sheet.Printed).ShouldBe(4);
    }

    [Fact]
    public void The_pages_token_is_the_documents_total_and_not_the_selections()
    {
        // The other half of OPEN-20's fallback. `{pages}` stays 4 under a one-page selection, so a
        // file called `2-of-4.png` says what it is; the selection's own count would call it
        // `2-of-1.png`, which is a name that describes no document.
        using PngRunResult run = Run(pages: "2", pngPattern: "{page}-of-{pages}.png");

        run.Output.FileNames().ShouldBe(["2-of-4.png"]);
    }

    [Fact]
    public void A_pattern_without_the_page_token_is_refused_and_leaves_the_directory_empty()
    {
        // FS-07 §10.4's own refusal — "a pattern lacking {page} with a multi-page document →
        // invalid input, exit 3" — reached through the pipeline for the first time, because it is a
        // rule about a page count and nothing could supply one before this arm existed.
        using PngRunResult run = Run(pngPattern: "sheet.png");

        PngNamePatternRefusedException refusal =
            run.Outcome.Failure.ShouldBeOfType<PngNamePatternRefusedException>();
        refusal.Code.ShouldBe(PngNamePatternErrorCode.MissingPageToken);
        refusal.Pattern.ShouldBe("sheet.png");
        refusal.Message.ShouldContain(PngNamePattern.PageToken);
        refusal.Remedy.ShouldContain(PngNamePattern.DefaultPattern);

        // FS-12 §10.3: not one file, and not one `.rendlio-partial` either. The expansion happens
        // before the first page is rasterised, so there was never a temp file to clean up — which
        // is the property the empty listing is evidence for.
        run.Output.FileNames().ShouldBeEmpty();
        run.Outcome.Outputs.ShouldBeEmpty();
    }

    [Fact]
    public void A_pattern_naming_a_fourth_token_is_refused_before_the_page_rule_is_reached()
    {
        // FS-07 OPEN-9's documented fallback, and its stated precedence: the unknown token is the
        // earlier fault, so a pattern that carries one AND lacks {page} is refused for the token —
        // the one whose remedy is not "add something you may have meant to write already".
        using PngRunResult run = Run(pngPattern: "{sheet}.png");

        PngNamePatternRefusedException refusal =
            run.Outcome.Failure.ShouldBeOfType<PngNamePatternRefusedException>();
        refusal.Code.ShouldBe(PngNamePatternErrorCode.UnknownToken);
        refusal.Message.ShouldContain("{sheet}");

        run.Output.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_stem_pattern_over_an_input_with_no_file_name_is_refused()
    {
        // FS-10 OPEN-22's documented fallback. FS-07 §10.4 makes {stem} "the input filename stem"
        // and FS-09 §2 reports no fileName for a piped run, so there is nothing to expand it from;
        // the branch that invents no name is the one that ships.
        using PngRunResult run = Run(fileName: null);

        PngStemUnavailableException refusal =
            run.Outcome.Failure.ShouldBeOfType<PngStemUnavailableException>();
        refusal.Pattern.ShouldBe(ConvertOptions.DefaultPngPattern);
        refusal.Message.ShouldContain(PngNamePattern.StemToken);
        refusal.Remedy.ShouldContain(PngNamePattern.PageToken);

        run.Output.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_piped_run_whose_pattern_needs_no_stem_converts_like_any_other()
    {
        // The other half of that row: {page} and {pages} are untouched, so the refusal above is
        // about the one token that has nothing to expand from rather than about piped input.
        using PngRunResult run = Run(fileName: null, pngPattern: "page-{page}.png");

        run.Outcome.Failure.ShouldBeNull();
        run.Output.FileNames().ShouldBe(["page-1.png", "page-2.png", "page-3.png", "page-4.png"]);
    }

    [Fact]
    public void An_unlicensed_run_paints_FS_15_9s_watermark_onto_every_page()
    {
        using PngRunResult run = Run(emitIr: true);

        // The IR side first, because that is where the layer is observable: FS-03 §12's layer 9 is
        // appended last by the page assembly and FS-15 §9 step 6 makes it a fillPath.
        foreach (IrPage page in run.EmittedIr().Pages)
        {
            page.Ops[^1].ShouldBeOfType<IrFillPathOp>();
        }

        // And the pixels, which is what a rasteriser that played every op but that one would still
        // have got wrong. Keyed on §9 step 6's own colour rather than on "some pixel is not white":
        // this workbook's cells DO print — three inline strings a sheet — so ink alone would be
        // satisfied by a page that dropped the watermark entirely. Text is drawn in black and its
        // anti-aliased edges are greys, and grey has red equal to green; rgba(200, 0, 0, 0.30) over
        // white does not. So a red-dominant pixel is the watermark and can be nothing else here.
        foreach ((string name, _) in Pinned)
        {
            using SKBitmap page = SKBitmap.Decode(run.Bytes(name))
                ?? throw new InvalidOperationException($"{name} did not decode.");

            IsWhite(page.GetPixel(1, 1)).ShouldBeTrue(
                $"{name}'s top-left corner is outside both the print area and FS-15 §9's band, so "
                + "it should be FS-07 §10.2's opaque white — the control for the claim below.");
            CarriesWatermarkInk(page).ShouldBeTrue(
                $"{name} carries no red-dominant pixel, so FS-15 §9's fillPath reached the display "
                + "list and not the raster.");
        }
    }

    [Fact]
    public void Emit_ir_writes_the_canonical_document_the_pages_were_drawn_from()
    {
        using PngRunResult run = Run(emitIr: true);

        // Beside the set and through the same scope, so a refusal after LAYOUT leaves neither the
        // pages nor the diagnostic (FS-12 §10).
        run.Output.FileNames().ShouldBe(
            [.. Pinned.Select(static page => page.Name).Append(IrName).Order(StringComparer.Ordinal)]);

        byte[] emitted = File.ReadAllBytes(run.Output.PathTo(IrName));
        DocumentIr parsed = IrJson.ReadUtf8(emitted);

        IrValidator.Validate(parsed).IsValid.ShouldBeTrue("FS-08 §7: --emit-ir writes only a document the validator accepts.");
        IrJson.WriteUtf8(parsed).ShouldBe(emitted, "FS-08 §6 makes IrJson the only serializer.");
    }

    [Fact]
    public void The_report_counts_the_files_that_were_written()
    {
        using PngRunResult run = Run();

        run.Report.PageCount.ShouldBe(Pinned.Length);
        run.Report.Sheets.Select(static sheet => sheet.Name).ShouldBe(
            ["A4Landscape", "UnknownCode", "ExplicitDimensions", "Default"]);
        run.Report.Sheets.Count(static sheet => sheet.Printed).ShouldBe(4);
    }

    [Fact]
    public void The_run_reports_the_three_warnings_this_workbook_earns_and_no_others()
    {
        // Two of them are the workbook's own subject at LAY/paper-orientation — W3001 for the
        // unknown paperSize code §5.1 substitutes Letter for, and W5002 for the Normal font this
        // package names and this build metric-substitutes. Neither of them is the raster's: FS-07 §11 declares no report entry, because nothing in
        // the op mapping is approximated (and `image`, the one thing that would be, is unreachable
        // at M1). So this list is what says the second emit arm added no deviation of its own.
        using PngRunResult run = Run();

        run.Report.Warnings.Select(static warning => warning.Code).Order(StringComparer.Ordinal)
            .ShouldBe(["W3001", "W5002", "W9001"]);
        run.Report.Result.Status.ShouldBe(ReportStatus.Warnings);
        run.Outcome.ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());
        run.Report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void Every_number_the_README_publishes_as_ground_truth_is_the_one_this_run_produces()
    {
        // The README's "Ground truth" table says outright that none of its values is a
        // transcription nothing checks. This is what makes that sentence true: each row below is one
        // cell of it, and editing a cell without editing the run reds here rather than sitting in
        // prose. The digests do NOT cover them — they pin the files, so they move when any of these
        // moves and also for a hundred other reasons, and they name none of them.
        RequireMeasuredVersion();

        using PngRunResult run = Run(emitIr: true);
        DocumentIr ir = run.EmittedIr();

        // The four page sizes, in the workbook's sheet order: A4 landscape, Letter (substituted for
        // the unknown code), A4 portrait (explicit dimensions), Letter (§5's defaults).
        ir.Pages.Select(static page => (page.WidthPt, page.HeightPt)).ShouldBe(
            [(841.8898, 595.2756), (612.0, 792.0), (595.2756, 841.8898), (612.0, 792.0)]);

        // …and the four rasters those sizes give at 96 dpi.
        Pinned.Select(page => HeaderOf(run.Bytes(page.Name))).ShouldBe(
            [(1123, 794), (816, 1056), (794, 1123), (816, 1056)]);

        Pinned.Select(page => run.Bytes(page.Name).Length).ShouldBe([30_110, 29_459, 30_245, 29_046]);
        File.ReadAllBytes(run.Output.PathTo(IrName)).Length.ShouldBe(
            916_612,
            "the README's emitted-IR size — large for four 17-op pages because each ends with "
            + "FS-15 §9's outlined watermark, which is the reason the README gives.");

        ir.Pages.Select(static page => page.Ops.Count).ShouldBe([17, 17, 17, 14]);
        ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>().Count().ShouldBe(
            12,
            "three inline-string cells per sheet, one text op each.");

        IrFont font = ir.Fonts.ShouldHaveSingleItem();
        font.Family.ShouldBe("Carlito");
        font.Weight.ShouldBe(400);
        font.Italic.ShouldBeFalse();

        run.Report.Features.Count.ShouldBe(3);
        run.Report.Fonts.Substitutions.Count.ShouldBe(1);
    }

    [Fact]
    public void A_directory_destination_is_refused_for_the_pdf_arm_and_a_file_one_for_the_raster_arm()
    {
        // The two halves of FS-10 OPEN-21's fallback, from the engine's side: `-o` names a directory
        // under --format png and a file under --format pdf, so a host that resolved the wrong kind
        // is told rather than left to write pages into a path that is a file's name. An argument
        // fault and not a ConversionRefusedException, for RenderCulture's reason — this is a value
        // that never passed the boundary owning it.
        using var output = new OutputDirectory();

        ConversionOutcome pagesToAFile = Convert(
            ConversionRun.Options(format: OutputFormat.Png),
            ConversionDestination.ToFile(output.PathTo("out.png")),
            fileName: "");

        pagesToAFile.Failure.ShouldBeOfType<ArgumentException>()
            .Message.ShouldContain("ToDirectory");

        ConversionOutcome documentToADirectory = Convert(
            ConversionRun.Options(),
            ConversionDestination.ToDirectory(output.FullPath),
            fileName: "");

        documentToADirectory.Failure.ShouldBeOfType<ArgumentException>()
            .Message.ShouldContain("ToFile");

        output.FileNames().ShouldBeEmpty();
    }

    /// <summary>The name <c>--emit-ir</c> writes under here. Nothing in FS-10 fixes it; the host chooses.</summary>
    private const string IrName = "out.ir.json";

    /// <summary>The fixture's committed input.</summary>
    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    /// <summary>Converts the fixture into a fresh directory as PNG.</summary>
    /// <param name="pages">FS-10's <c>--pages</c>.</param>
    /// <param name="pngPattern">FS-10's <c>--png-pattern</c>; its default when omitted.</param>
    /// <param name="emitIr">Whether to ask for <c>--emit-ir</c> beside the set.</param>
    /// <param name="fileName">
    /// The FS-09 §2 <c>input.fileName</c>: the file's own name when left at <c>""</c>, or
    /// <see langword="null"/> to stand in for FS-10 §2's <c>-</c>, which reports no name.
    /// </param>
    /// <returns>The run. The caller disposes it.</returns>
    private static PngRunResult Run(
        string? pages = null,
        string? pngPattern = null,
        bool emitIr = false,
        string? fileName = "") =>
        new(
            ConversionRun.Options(
                pages: pages,
                format: OutputFormat.Png,
                dpi: Dpi,
                pngPattern: pngPattern),
            emitIr,
            fileName);

    /// <summary>One conversion of the fixture to an arbitrary destination.</summary>
    /// <param name="options">The run's options.</param>
    /// <param name="destination">Where it writes.</param>
    /// <param name="fileName">The FS-09 §2 input file name.</param>
    /// <returns>The protocol's outcome.</returns>
    private static ConversionOutcome Convert(
        ConvertOptions options,
        ConversionDestination destination,
        string? fileName) =>
        ConversionEngine.Convert(
            ConversionRun.Request(InputPath, options, fileName),
            WorkbookConversion.ForFile(InputPath, destination, ConversionRun.Unlicensed),
            static _ => { });

    /// <summary>Lower-case hex SHA-256, the spelling every digest in this repo is written in.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The digest.</returns>
    private static string Digest(byte[] bytes) =>
        System.Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>The pixel dimensions an encoded PNG declares in its <c>IHDR</c>.</summary>
    /// <param name="png">The file's bytes.</param>
    /// <returns>Width and height, in pixels.</returns>
    /// <remarks>
    /// Read out of the chunk the walker found rather than off a fixed offset: IHDR is first by the
    /// format's own rule, and taking it from the walk means a file whose chunk lengths do not hold
    /// throws instead of yielding two plausible numbers.
    /// </remarks>
    private static (int Width, int Height) HeaderOf(byte[] png)
    {
        PngChunk header = PngChunks.Read(png)[0];
        header.Type.ShouldBe("IHDR");

        return (
            BinaryPrimitives.ReadInt32BigEndian(header.Data.AsSpan(0, 4)),
            BinaryPrimitives.ReadInt32BigEndian(header.Data.AsSpan(4, 4)));
    }

    /// <summary>Whether a decoded page carries a pixel only FS-15 §9's watermark can have put there.</summary>
    /// <param name="page">The decoded file.</param>
    /// <returns>Whether the band was painted.</returns>
    /// <remarks>
    /// <para>
    /// FS-15 §9 step 6 fills the watermark path with <c>rgba(200, 0, 0, 0.30)</c>, and it is the
    /// only non-grey paint any page of this fixture carries: the page background is white and the
    /// cell text is black, both of which have red equal to green at every anti-aliasing level. So
    /// "red strictly above green" is the watermark's signature and nothing else's.
    /// </para>
    /// <para>
    /// Sampled every fourth row and column, which is sixteen times fewer reads than the page has
    /// pixels and still cannot miss the band: §9 steps 4-5 scale the text to 80% of the page
    /// diagonal and centre it, so its strokes are many pixels wide at any resolution §10.1 admits.
    /// </para>
    /// </remarks>
    private static bool CarriesWatermarkInk(SKBitmap page)
    {
        for (int y = 0; y < page.Height; y += 4)
        {
            for (int x = 0; x < page.Width; x += 4)
            {
                SKColor pixel = page.GetPixel(x, y);
                if (pixel.Red > pixel.Green)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether a pixel is FS-07 §10.2's opaque white page background.</summary>
    /// <param name="pixel">The sampled pixel.</param>
    /// <returns>Whether it is <c>#FFFFFFFF</c>.</returns>
    private static bool IsWhite(SKColor pixel) => pixel == PngRasteriser.PageBackground;

    /// <summary>Refuses to compare a measured digest against a build the measurement was not taken on.</summary>
    private static void RequireMeasuredVersion() =>
        RendlioBuild.Version.ShouldBe(
            MeasuredEngineVersion,
            "the per-page digests in this class were measured at one engine version. Re-measure "
            + "them and move the constants together.");

    /// <summary>
    /// One run of the raster arm through <see cref="ConversionEngine.Convert"/>, with the directory
    /// it wrote into.
    /// </summary>
    /// <remarks>
    /// Through the engine rather than by calling the pipeline directly, for
    /// <see cref="ConversionRunResult"/>'s reason: half of what makes a conversion a conversion is
    /// the protocol around it — the governor, the FS-12 §10 scope, the report emitted exactly once —
    /// and on this arm that half is the whole subject, because "all four pages or none" is the
    /// commit's property and not the rasteriser's.
    /// </remarks>
    private sealed class PngRunResult : IDisposable
    {
        /// <summary>Converts the fixture into a fresh directory.</summary>
        /// <param name="options">The run's options.</param>
        /// <param name="emitIr">Whether to ask for FS-10 §2's <c>--emit-ir</c> beside the set.</param>
        /// <param name="fileName">The FS-09 §2 input file name, or null for a piped run.</param>
        internal PngRunResult(ConvertOptions options, bool emitIr, string? fileName)
        {
            Output = new OutputDirectory();
            Outcome = Convert(
                options,
                ConversionDestination.ToDirectory(
                    Output.FullPath,
                    emitIr ? Output.PathTo(IrName) : null),
                fileName);
        }

        /// <summary>The protocol's own result: the sealed report, the promoted outputs, any failure.</summary>
        internal ConversionOutcome Outcome { get; }

        /// <summary>The directory the run wrote into.</summary>
        internal OutputDirectory Output { get; }

        /// <summary>The sealed report.</summary>
        internal CompatibilityReport Report => Outcome.Report;

        /// <summary>One written page, read back off disk.</summary>
        /// <param name="name">The file's name.</param>
        /// <returns>Its bytes.</returns>
        internal byte[] Bytes(string name) => File.ReadAllBytes(Output.PathTo(name));

        /// <summary>The IR the run wrote beside its pages.</summary>
        /// <returns>The parsed document.</returns>
        internal DocumentIr EmittedIr() => IrJson.ReadUtf8(File.ReadAllBytes(Output.PathTo(IrName)));

        public void Dispose() => Output.Dispose();
    }
}
