using System.Buffers.Binary;
using System.Globalization;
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
        // by this fixture: OPEN-7 is closed for both back-ends — the raster half by RE-1232's
        // §11 `Image` row, the PDF half by RE-1231's §6 table — and this workbook carries no
        // images[] entry for either to draw). So this list is what says the second emit arm added
        // no deviation of its own.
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

        // The two entries, named rather than counted: the unknown paperSize code §5.1 substitutes
        // Letter for, and FS-03 OPEN-46's clip — eleven of this workbook's twelve cells are a text
        // wider than column A with nothing significant in B onwards, so §8.8's walk runs out of
        // print range and §8.10 cuts each of them at A's right edge. `Default!A1` is the twelfth
        // and is the control: its text fits its column, so it is not a §8.8 candidate and earns
        // nothing.
        //
        // Two and not four: this package names Calibri, FS-06 §3's metric-substitute row answers
        // it, and §3.1 grades that class `rendered` — which the convert-mode filter then drops
        // (FS-09 §3). The substitution itself is not dropped with it; the `fonts.substitutions[]`
        // row asserted below is what states it, in both modes and under no filter, and the
        // `IrFont` above is what draws it. So the deviations this page took are the paper size and
        // the clip, and features[] now says exactly that.
        run.Report.Features.Select(static entry => $"{entry.Id}/{entry.Status}/{entry.Count}").ShouldBe(
            [
                "F-LAY-paper/Approximated/1",
                "F-LAY-spill/Approximated/11",
            ]);
        run.Report.Features.Single(static entry => entry.Id == Features.F_LAY_Spill)
            .Locations.Select(static location => $"{location.Sheet}!{location.Ref}")
            .ShouldBe(
                [
                    "A4Landscape!A1", "A4Landscape!A2", "A4Landscape!A3",
                    "Default!A2", "Default!A3",
                    "ExplicitDimensions!A1", "ExplicitDimensions!A2", "ExplicitDimensions!A3",
                    "UnknownCode!A1", "UnknownCode!A2", "UnknownCode!A3",
                ]);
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

    [Fact]
    public void Nothing_is_promoted_when_the_run_fails_after_every_page_has_been_written()
    {
        // FS-12 §10 item 2 — "Multi-page PNG output renames only after all pages succeeded" — over a
        // set that really was written. Every other refusal in this class is raised *before* the
        // first page is rasterised, so the empty directory those tests assert proves only that
        // nothing was attempted; the all-or-nothing claim itself needs a failure with partials on
        // disk, and this is the one place that has one.
        //
        // The obstruction is on the `--emit-ir` temp path and on nothing else: the four page names
        // are unobstructed, and `WritePages` calls `WriteIr` only after the last of them has
        // returned. So a run that fails here is a run whose four `.rendlio-partial` files all
        // existed — which is what makes the empty listing below evidence rather than a
        // tautology; the raised exception's own stack names `WriteIr` as its origin. A directory
        // standing where a temp file belongs is PartialOutputScopeTests' own device for this:
        // permanent, provoked on demand, refused identically on Windows and POSIX.
        using var output = new OutputDirectory();
        output.PlantDirectory(IrName + PartialOutputScope.PartialSuffix);

        ConversionOutcome outcome = Convert(
            ConversionRun.Options(format: OutputFormat.Png, dpi: Dpi, pngPattern: "p{page}.png"),
            ConversionDestination.ToDirectory(output.FullPath, output.PathTo(IrName)),
            fileName: "");

        // Windows refuses the delete with UnauthorizedAccessException and POSIX maps EISDIR onto the
        // same type; the common base keeps this about the protocol rather than about the platform.
        outcome.Failure.ShouldBeAssignableTo<SystemException>();

        // Not one promoted page, and not one leftover temp file: the commit was never reached, and
        // FS-12 §10.3's disposal deleted the four partials the run had already written.
        outcome.Outputs.ShouldBeEmpty();
        output.FileNames().ShouldBeEmpty();
        outcome.ExitCode.ShouldBe(5);
    }

    [Fact]
    public void A_destination_directory_that_is_not_there_fails_the_run_and_creates_nothing()
    {
        // FS-10 OPEN-21's fallback says the `-o` directory must already exist, and says in the same
        // row what a library caller who skips the pre-flight gets until the CLI's own lands: "exit 5
        // rather than exit 3". That sentence is a promise about this build and nothing asserted it.
        // The second half matters more than the exit code: a run that quietly created the tree would
        // be the irreversible act the row rules out, so its absence is pinned too.
        using var output = new OutputDirectory();
        string absent = output.PathTo("pages");

        ConversionOutcome outcome = Convert(
            ConversionRun.Options(format: OutputFormat.Png, dpi: Dpi),
            ConversionDestination.ToDirectory(absent),
            fileName: "");

        outcome.Failure.ShouldBeAssignableTo<SystemException>();
        outcome.ExitCode.ShouldBe(5);
        outcome.Outputs.ShouldBeEmpty();

        Directory.Exists(absent).ShouldBeFalse(
            "the run created the directory FS-10 OPEN-21 says it has to find already there.");
        output.FileNames().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_names_and_the_bytes_are_the_same_under_any_current_culture(string culture)
    {
        // FS-00 §3 R4 over the raster arm. WorkbookToPdfFixtureTests makes the same claim for the
        // emitter over another workbook; this one is not a copy of it, because both of its halves
        // are new. The pixels come out of a different back-end — Skia's rasteriser and
        // TrueTypeFace's own reading of the `glyf` record — and this workbook reaches it through
        // FS-03 §5.1's paperSize lookup, which the PDF fixture's does not. And the file NAME is a
        // surface the PDF arm has not got at all: FS-07 §10.4 expands two numeric tokens into
        // something a shell script then sorts, so a name that varied with the host would be a
        // directory a caller could not enumerate.
        //
        // The three tags are hostile in three ways (de-DE's separators, tr-TR's dotless 'I' through
        // every family-name comparison FS-06 §6 makes, ar-SA's Umm al-Qura calendar), and both
        // halves are asserted against the constants above rather than against a second run taken
        // here, so a path that reads the culture identically on both sides cannot agree with itself
        // and pass.
        RequireMeasuredVersion();

        string invariant = ConversionRun.ReferenceDate.ToString("d", CultureInfo.InvariantCulture);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Self-check, for WorkbookToPdfFixtureTests' reason: on a host with no ICU data every
            // assertion below would pass while exercising nothing. The probe is the run's own
            // reference date, which is culture-sensitive under all three tags.
            ConversionRun.ReferenceDate.ToString("d", CultureInfo.CurrentCulture).ShouldNotBe(
                invariant,
                $"{culture} rendered a date exactly as the invariant culture does, so this host is "
                + "not applying culture data and this test is not exercising what it claims to.");

            using PngRunResult run = Run();

            run.Output.FileNames().ShouldBe(
                [.. Pinned.Select(static page => page.Name)],
                $"a conversion under {culture} named its pages differently, so FS-07 §10.4's "
                + "expansion read the ambient culture.");

            foreach ((string name, string expected) in Pinned)
            {
                Digest(run.Bytes(name)).ShouldBe(
                    expected,
                    $"a run under {culture} rasterised {name} differently from every other run, so "
                    + "something between the workbook's bytes and the pixels read the host's "
                    + "locale. FS-02 §1 forbids exactly that.");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_non_deterministic_raster_run_needs_no_entropy_and_writes_the_same_bytes()
    {
        // FS-07 §8.6 makes a non-deterministic run differ from a deterministic one only in real UTC
        // timestamps and a random document id, and §10.3 puts neither into a PNG. Two consequences,
        // and both are asserted because each fails on its own:
        //
        //  * the sixteen entropy bytes the PDF arm refuses a run for are not asked of a raster one,
        //    which is what an eager `Entropy(request)` at the top of the pipeline would break — it
        //    would refuse a PNG run for want of a value no PNG can carry; and
        //  * the two modes therefore produce the same files, byte for byte, which is the only form
        //    §8.6's "differ ONLY in" can take on an arm that has neither of the two things.
        RequireMeasuredVersion();

        ConversionRequest request = ConversionRun.Request(
            InputPath,
            ConversionRun.Options(deterministic: false, format: OutputFormat.Png, dpi: Dpi))
            with
        { Entropy = null };

        using var output = new OutputDirectory();
        ConversionOutcome outcome = ConversionEngine.Convert(
            request,
            WorkbookConversion.ForFile(
                InputPath,
                ConversionDestination.ToDirectory(output.FullPath),
                ConversionRun.Unlicensed,

                // FS-11 §2.7's engine source stated rather than inherited. This class pins SHA-256
                // page digests, so it is the one place a probe deciding differently on a fresh
                // checkout and on a runner would show up as a byte difference — see
                // RecalcEngineSources.
                RecalcEngineSources.None),
            static _ => { });

        outcome.Failure.ShouldBeNull();
        output.FileNames().ShouldBe([.. Pinned.Select(static page => page.Name)]);

        foreach ((string name, string expected) in Pinned)
        {
            Digest(File.ReadAllBytes(output.PathTo(name))).ShouldBe(
                expected,
                $"{name} differs between a deterministic and a non-deterministic run, so something "
                + "the raster arm writes is a function of the mode — and FS-07 §10.3 leaves nothing "
                + "in a PNG for it to be.");
        }
    }

    [Fact]
    public void A_one_page_selection_is_still_refused_a_pattern_that_names_no_page()
    {
        // The cost FS-07 OPEN-20 records rather than leaves to be discovered: because {page} counts
        // the DOCUMENT's pages, §10.4's missing-{page} refusal is measured against the document too
        // — so this run is refused although it would have written exactly one file and no two names
        // could have collided. Stated in the row and made falsifiable here: the day the ruling moves
        // to the selection's numbering, this stops being a refusal and this test is what says so.
        using PngRunResult run = Run(pages: "2", pngPattern: "sheet.png");

        run.Outcome.Failure.ShouldBeOfType<PngNamePatternRefusedException>()
            .Code.ShouldBe(PngNamePatternErrorCode.MissingPageToken);
        run.Output.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void The_stem_is_the_reported_input_file_name_and_not_the_path_the_pipeline_opened()
    {
        // FS-07 §10.4 makes {stem} "the input filename stem" and FS-09 §2 is where a run's file name
        // comes from — `input.fileName`, which the host resolves and which is not the path the bytes
        // were read from. The two differ in the case FS-10 §2 already has: `-` buffers stdin to a
        // guarded temp file (OPEN-17), so a pipeline that named its pages after the file it opened
        // would name them after that temp file. Every other run in this class passes a name that
        // happens to match the path, which is exactly the coincidence this one removes.
        using PngRunResult run = Run(fileName: "Q3 Report.xlsm");

        run.Outcome.Failure.ShouldBeNull();
        run.Output.FileNames().ShouldBe(
            ["Q3 Report-1.png", "Q3 Report-2.png", "Q3 Report-3.png", "Q3 Report-4.png"]);
    }

    [Theory]
    [InlineData(PngGeometry.MinimumDpi - 1)]
    [InlineData(PngGeometry.MaximumDpi + 1)]
    public void A_dpi_outside_FS_07_10_1s_range_throws_rather_than_being_clamped(int dpi)
    {
        // FS-10 §2's reader refuses 95 and 601 with exit 3 before a run begins, so a value that
        // reaches the rasteriser is a wiring fault rather than user input — and the branch that
        // ships is the one that throws. A clamp would be FS-00 §3 R2's silent approximation with
        // nothing to show for it: a page rasterised at a resolution nobody asked for and no report
        // entry naming the substitution.
        using PngRunResult run = Run(dpi: dpi);

        run.Outcome.Failure.ShouldBeOfType<ArgumentOutOfRangeException>();
        run.Outcome.ExitCode.ShouldBe(5);
        run.Output.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void The_raster_arms_image_seam_defaults_to_the_governors_own_image_budget()
    {
        // FS-12 §11.2's RENDLIO_MAX_IMAGE_PIXELS reaches the raster back-end as a value on FS-07
        // §11's images[] seam: this arm builds the table with the run's own governor limit, and a
        // caller who builds one without a limit gets the front's default. That default is a
        // LITERAL, and it has to be — src/Rendlio.Render.Png references neither ResourceLimits nor
        // the environment (RENDLIO001/002), so it cannot read the number it is a copy of.
        //
        // This project is where both halves are visible at once, which is what makes the copy
        // checkable. Left unchecked, a change to the governor's default would leave the raster
        // front quietly refusing pictures the operator's own limit admits — not a crash and not a
        // wrong pixel, but an image reported `unsupported` for F-PDF-images on a document nothing
        // else in the run objects to.
        Assert.Equal(
            Rendlio.Ooxml.ResourceLimits.Defaults.MaxImagePixels,
            new PngImageTable([]).MaxImagePixels);
    }

    [Fact]
    public void The_face_source_refuses_a_resolver_it_was_not_given()
    {
        // The seam's own argument check, which the conversions above cannot reach. Without it a null
        // resolver would surface as a NullReferenceException from inside a page's first text op —
        // the point furthest from the wiring mistake that caused it.
        Should.Throw<ArgumentNullException>(static () => new ResolverFaceSource(null!));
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
    /// <param name="dpi">
    /// FS-10 §2's <c>--dpi</c>; <see cref="Dpi"/>, the resolution the digests were measured at,
    /// when omitted. Named only by the run that asks what happens to a value FS-10 §2's reader
    /// would already have refused.
    /// </param>
    /// <returns>The run. The caller disposes it.</returns>
    private static PngRunResult Run(
        string? pages = null,
        string? pngPattern = null,
        bool emitIr = false,
        string? fileName = "",
        int dpi = Dpi) =>
        new(
            ConversionRun.Options(
                pages: pages,
                format: OutputFormat.Png,
                dpi: dpi,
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
            WorkbookConversion.ForFile(
                InputPath,
                destination,
                ConversionRun.Unlicensed,
                RecalcEngineSources.None),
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
