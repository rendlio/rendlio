using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Licensing;
using Rendlio.Render.Pdf;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/workbook-to-pdf</c>: a workbook's bytes to a PDF 1.7 file through
/// <see cref="ConversionEngine.Convert"/>, with no CLI involved — FS-00 §3's pipeline end to end.
/// </summary>
/// <remarks>
/// <para>
/// Every assertion here is over the <em>produced file</em> or the <em>sealed report</em>, never over
/// an intermediate the pipeline happened to hand back: the point of this fixture is that the stages
/// compose, and a test reading the stage outputs would pass over a composition that dropped one.
/// The PDF is read with <see cref="PdfFile"/> — the tree's own reader, compiled in from
/// <c>tests/Rendlio.Render.Pdf.Tests</c> rather than written a second time, so the escaped-paren
/// trap ADR-001 Addendum A arm 7 records is not re-learned here.
/// </para>
/// <para>
/// The fixture's README carries the intent, the provenance and the numbers; this file is what makes
/// each of them falsifiable.
/// </para>
/// </remarks>
public sealed class WorkbookToPdfFixtureTests
{
    /// <summary>
    /// The digest of the deterministic document, one constant both platforms assert against —
    /// <c>TXT/subset-determinism</c>'s pattern, and FS-07 §8's acceptance ("the corpus sample is
    /// emitted on linux-x64 and win-x64 and cross-compared") reduced to one file.
    /// </summary>
    /// <remarks>
    /// It moves whenever anything from the parse to the last PDF operand moves, which is what makes
    /// it worth having and also what makes it a bad first thing to read on a failure: the assertions
    /// above it name what changed, and this one says only that something did. <b>One of the things
    /// that moves it is not in this tree's geometry at all</b> — see
    /// <see cref="DeterministicPdfEngineVersion"/>.
    /// </remarks>
    /// <remarks>
    /// <b>Re-measured at RE-1152, and again at RE-1154.</b> FS-10 §7.1 gained three keys at the
    /// first — <c>activeSheet</c>, <c>ranges</c>, <c>splitSheets</c> — and a fourth,
    /// <c>regionalProfile</c>, at the second; FS-07 §8.2 derives a deterministic document's
    /// <c>/ID</c> from <c>SHA-256(inputBytes ‖ canonicalizedOptionsJson)</c>, so every key added to
    /// the form moves this digest for an unchanged command line. §7.1 says so outright and calls it
    /// an ordinary change before first public release. Nothing else about the document moved: the
    /// byte counts this class pins are unchanged, which is what says the sixteen id bytes are the
    /// whole of the difference.
    /// </remarks>
    private const string DeterministicPdfSha256 =
        "2e8637417e0c31ac7b2762a1beecb757e029333544dc4eeb2703b12288a7f1c7";

    /// <summary>
    /// The engine version <see cref="DeterministicPdfSha256"/> was measured at, and the one thing
    /// about that digest a reader would not guess.
    /// </summary>
    /// <remarks>
    /// FS-07 §9 makes <c>Producer</c> <c>Rendlio Sheets &lt;semver&gt;</c>, so the version is a
    /// string inside every document this pipeline writes and a release bump moves the digest without
    /// moving a single coordinate. It moves the two <em>byte counts</em> this class pins for the
    /// same reason — the PDF's own length, and the emitted IR's, since FS-08 §3 carries the version
    /// in <c>meta.engineVersion</c> too. <see cref="RequireMeasuredVersion"/> is checked before all
    /// three so the failure names that cause instead of leaving a hex or a byte count to be
    /// diagnosed. The release date and the commit reach neither artefact.
    /// </remarks>
    private const string DeterministicPdfEngineVersion = "1.0.0";

    /// <summary>The FS-07 §1 header a <see cref="PdfProfile.Pdf17"/> document opens with.</summary>
    private const string Header = "%PDF-1.7";

    [Fact]
    public void The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is()
    {
        // spec/excel-verdicts.json carries this workbook's hash and evidence by pointing at
        // TXT/metrics-default-row-height's row, because they are the same file. Regenerating either
        // one therefore reds this named test rather than letting that hash go stale — the
        // arrangement PNG/cli-pages introduced and this fixture copies.
        byte[] here = File.ReadAllBytes(ConversionRun.InputPath);
        byte[] source = File.ReadAllBytes(
            Path.Combine(RepoPaths.Fixture("TXT/metrics-default-row-height"), "input.xlsx"));

        here.ShouldBe(source);
    }

    [Fact]
    public void A_workbook_becomes_one_pdf_17_document_with_no_cli_involved()
    {
        using ConversionRunResult run = ConversionRun.Run();

        run.Outcome.Failure.ShouldBeNull();
        run.Outcome.Outputs.ShouldHaveSingleItem()
            .ShouldBe(run.Output.PathTo(ConversionRun.DocumentName));
        run.Output.FileNames().ShouldBe([ConversionRun.DocumentName]);

        new PdfFile(run.Pdf).Header.ShouldBe(Header);
    }

    [Fact]
    public void Two_deterministic_runs_are_byte_identical()
    {
        // FS-07 §8's acceptance, at the only level that covers the whole pipeline: two runs of one
        // workbook under one set of options, compared as files. A subset tag, a font id, an object
        // number or a Flate byte that varied would move this and nothing else in the suite.
        using ConversionRunResult first = ConversionRun.Run();
        using ConversionRunResult second = ConversionRun.Run();

        second.Pdf.ShouldBe(first.Pdf);
    }

    [Fact]
    public void The_deterministic_document_hashes_to_one_constant_on_every_platform()
    {
        RequireMeasuredVersion();

        using ConversionRunResult run = ConversionRun.Run();

        Convert.ToHexString(SHA256.HashData(run.Pdf)).ToLowerInvariant()
            .ShouldBe(
                DeterministicPdfSha256,
                "FS-07 §8 cross-compares a deterministic emission between linux-x64 and win-x64, "
                + "and this fixture is that comparison for one workbook: the Windows run and the "
                + "Ubuntu run assert against this same constant.");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_whole_pipeline_writes_the_same_document_under_any_current_culture(string culture)
    {
        RequireMeasuredVersion();

        // FS-00 §3 R4 over the composition, where CanonicalOptionsTests makes the same claim for one
        // of its inputs. §7.1's form is culture-free and that is asserted there; this asserts it of
        // everything downstream — every coordinate the content stream formats, the /W arrays and
        // /Widths, the subset tags, the xref offsets, and FS-07 §8.1's two DocInfo dates. Each tag
        // below is hostile in a different way, and all three are needed: de-DE writes a comma where
        // a PDF operand may only carry a dot, tr-TR lower-cases 'I' to a dotless one — which a
        // subset tag or a name spelled through the ambient culture would carry into the file — and
        // ar-SA selects both Arabic-Indic digits and a Umm al-Qura year, so a date formatted
        // culture-sensitively lands in the wrong millennium rather than merely the wrong shape.
        //
        // Asserted against the pinned digest rather than against a second run taken here, so that a
        // path which reads the culture identically on both sides cannot agree with itself and pass.
        string invariant = ConversionRun.ReferenceDate.ToString("d", CultureInfo.InvariantCulture);

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Self-check, because this whole theory is vacuous if the culture is not live: the repo
            // builds with InvariantGlobalization=true and this project opts out (see the csproj), so
            // on a host that turned the switch back on — or one with no ICU at all — `new
            // CultureInfo("de-DE")` still carries the name and behaves invariantly, and every
            // assertion below would pass while testing nothing. The probe is the run's own reference
            // date, which is the value FS-07 §8.1's DocInfo pair is built from.
            ConversionRun.ReferenceDate.ToString("d", CultureInfo.CurrentCulture).ShouldNotBe(
                invariant,
                $"{culture} rendered a date exactly as the invariant culture does, so this host is "
                + "not applying culture data and this test is not exercising what it claims to.");

            using ConversionRunResult run = ConversionRun.Run();

            Convert.ToHexString(SHA256.HashData(run.Pdf)).ToLowerInvariant()
                .ShouldBe(
                    DeterministicPdfSha256,
                    $"a conversion run under {culture} wrote a different document from the one every "
                    + "other run writes, so something between the workbook's bytes and the file read "
                    + "the ambient culture. FS-02 §1 forbids exactly that: a rendered page may not be "
                    + "a function of the host's locale.");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Both_ID_entries_are_FS_07_8_2s_digest_of_the_input_and_the_canonical_options()
    {
        using ConversionRunResult run = ConversionRun.Run();

        // Derived here from the two halves §8.2 names, not transcribed: the options half goes
        // through CanonicalOptions, which is the same single implementation the engine used, so
        // what this pins is that the engine hashed the INPUT BYTES and those options — not that a
        // constant in a test still matches a constant in the source.
        byte[] expected =
        [
            .. SHA256.HashData(
                    [
                        .. File.ReadAllBytes(ConversionRun.InputPath),
                        .. CanonicalOptions.ToUtf8(run.Request.Options, run.Request.Limits),
                    ])
                .Take(PdfDocMeta.DocumentIdLength),
        ];

        string hex = Convert.ToHexString(expected);
        new PdfFile(run.Pdf).DocumentIds.ShouldBe([hex, hex]);
    }

    [Fact]
    public void A_non_deterministic_run_writes_the_hosts_entropy_and_the_hosts_instant()
    {
        // FS-07 §8.6: a non-deterministic run differs from a deterministic one ONLY in real UTC
        // timestamps and a random document id — and neither is produced here, because FS-00 §9 bans
        // both sources from src/Rendlio.*. So the assertion is that the engine wrote the bytes and
        // the instant it was handed, which is what makes that ban implementable at all.
        using ConversionRunResult run = ConversionRun.Run(ConversionRun.Options(deterministic: false));

        var file = new PdfFile(run.Pdf);
        string hex = Convert.ToHexString(ConversionRun.Entropy.ToArray());
        file.DocumentIds.ShouldBe([hex, hex]);

        string dates = PdfDates.Format(ConversionRun.Now);
        PdfFile.LiteralString(file.Info.Body, "/CreationDate").ShouldBe(dates);
        PdfFile.LiteralString(file.Info.Body, "/ModDate").ShouldBe(dates);
    }

    [Fact]
    public void A_deterministic_run_pins_both_dates_to_FS_07_8_1s_instant()
    {
        using ConversionRunResult run = ConversionRun.Run();

        var file = new PdfFile(run.Pdf);
        PdfFile.LiteralString(file.Info.Body, "/CreationDate").ShouldBe(PdfDates.DeterministicText);
        PdfFile.LiteralString(file.Info.Body, "/ModDate").ShouldBe(PdfDates.DeterministicText);
    }

    [Fact]
    public void DocInfo_carries_FS_07_9s_Producer_Creator_and_the_file_name_stem()
    {
        using ConversionRunResult run = ConversionRun.Run();

        var file = new PdfFile(run.Pdf);

        // §9's Producer is `Rendlio Sheets <semver>` and PdfSharp reserves the entry and rewrites
        // it — ADR-001 Addendum A arm 4 — so what stands in the file is what PdfSharpEmitter.EndDoc
        // put back. The assertion is over the produced bytes for exactly that reason.
        PdfFile.LiteralString(file.Info.Body, "/Producer")
            .ShouldBe($"{EngineInfo.Name} {RendlioBuild.Version}");
        PdfFile.LiteralString(file.Info.Body, "/Creator").ShouldBe(EngineInfo.Name);

        // §9's Title rule 2: null IrMeta.Title with a file input is that file's name stem.
        PdfFile.LiteralString(file.Info.Body, "/Title")
            .ShouldBe(Path.GetFileNameWithoutExtension(ConversionRun.InputPath));
    }

    [Fact]
    public void A_title_the_run_asked_for_is_carried_verbatim()
    {
        // §9's Title rule 1: IrMeta.Title verbatim when non-null, "whatever put it there" — here
        // FS-10 §2's --title, through RenderOptions.Title and the IR's meta.
        using ConversionRunResult run = ConversionRun.Run(ConversionRun.Options(title: "Q3 figures"));

        PdfFile.LiteralString(new PdfFile(run.Pdf).Info.Body, "/Title").ShouldBe("Q3 figures");
    }

    [Fact]
    public void A_piped_run_that_asked_for_no_title_omits_the_field()
    {
        // §9's Title rule 3, and FS-07 OPEN-4's documented fallback: a stdin input has no stem to
        // take, so the entry is absent rather than empty. FS-09 §2 reports no fileName for such a
        // run, which is the fact this stands in for.
        using ConversionRunResult run = ConversionRun.Run(fileName: null);

        PdfFile.LiteralString(new PdfFile(run.Pdf).Info.Body, "/Title").ShouldBeNull();
    }

    [Fact]
    public void Every_font_the_document_declares_is_embedded_and_carries_a_subset_tag()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true);

        DocumentIr ir = EmittedIr(run);
        var file = new PdfFile(run.Pdf);

        ir.Fonts.ShouldNotBeEmpty("the fixture's cells carry text, so LAYOUT resolved at least one face.");

        // Positionally, not by family — see Type0For. A `.Single(name.EndsWith("+" + family))` reads
        // as a lookup and is really two claims rolled together, the wrong one of which is silent: it
        // throws on the first workbook whose regular and bold Carlito are two IrFonts of one family,
        // and it makes the tag assertion a tautology, since the same call that finds the name is
        // what strips the tag from it.
        for (int fontId = 0; fontId < ir.Fonts.Count; fontId++)
        {
            IrFont font = ir.Fonts[fontId];
            string baseFont = PdfFontObjects.NameValue(Type0For(file, ir, fontId), "/BaseFont");

            // FS-06 §11.5's TAG+Family, split at the plus rather than searched for: six upper-case
            // letters, then the family THIS entry declares. The tag itself is content-derived and
            // FS-06 owns its derivation, so what is asserted is its shape — and that the embedded
            // font in this position is the one the IR declares in this position, which is what
            // FS-07 §1's "in array order" means and what a family-keyed lookup cannot see.
            string[] halves = baseFont.Split('+');
            halves.Length.ShouldBe(2, $"FS-06 §11.5's name is TAG+Family; '{baseFont}' is not.");
            halves[1].ShouldBe(
                font.Family,
                $"IR font {fontId.ToString(CultureInfo.InvariantCulture)} declares "
                + $"'{font.Family}' and the embedded font in that position names '{halves[1]}'.");

            string tag = halves[0];
            tag.Length.ShouldBe(6, $"FS-06 §11.5's tag is six letters; '{baseFont}' carries '{tag}'.");
            tag.All(static letter => letter is >= 'A' and <= 'Z')
                .ShouldBeTrue($"FS-06 §11.5's tag is six upper-case letters; '{tag}' is not.");
        }
    }

    [Fact]
    public void Every_gid_a_text_op_draws_is_in_the_embedded_subset()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true);

        DocumentIr ir = EmittedIr(run);
        var file = new PdfFile(run.Pdf);

        var drawn = new Dictionary<int, HashSet<ushort>>();
        foreach (IrTextOp text in ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>())
        {
            HashSet<ushort> gids = drawn.TryGetValue(text.FontId, out HashSet<ushort>? existing)
                ? existing
                : drawn[text.FontId] = [];

            foreach (IrGlyph glyph in text.Glyphs)
            {
                gids.Add(glyph.Gid);
            }
        }

        drawn.ShouldNotBeEmpty("the fixture draws text, so at least one font is used.");

        foreach ((int fontId, HashSet<ushort> gids) in drawn)
        {
            // The /W array is written from GidToAdvance over UsedGids and from nothing else
            // (PdfEmbeddedFont.WidthsArray), so its index set IS the retained set as the emitter
            // received it. A gid drawn on a page and missing from it would be a glyph the subset
            // dropped — the one failure FS-06 §11.1's union exists to prevent, and the one a
            // stage-level test cannot see because each stage's own view of it is complete.
            HashSet<ushort> retained = RetainedGids(file, ir, fontId);
            foreach (ushort gid in gids.Order())
            {
                retained.ShouldContain(
                    gid,
                    $"gid {gid.ToString(CultureInfo.InvariantCulture)} is drawn by a text op on "
                    + $"font {fontId.ToString(CultureInfo.InvariantCulture)} and is not in the "
                    + "embedded subset.");
            }
        }
    }

    [Fact]
    public void The_report_carries_the_page_count_the_document_has()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true);

        run.Report.PageCount.ShouldBe(1, "the fixture is three text cells on one sheet.");
        EmittedIr(run).Pages.Count.ShouldBe(run.Report.PageCount);
    }

    [Fact]
    public void Every_number_the_README_publishes_as_ground_truth_is_the_one_this_run_produces()
    {
        // The README's "Ground truth" table says outright that none of its values is a transcription
        // nothing checks. This is what makes that sentence true: each row below is one cell of it,
        // and editing a cell without editing the run reds here rather than sitting in prose.
        //
        // DeterministicPdfSha256 does NOT cover them. It pins the file, so it moves when any of
        // these moves — but it moves the same way for a hundred other reasons and names none of
        // them, which is the difference between a digest and an assertion.
        RequireMeasuredVersion();

        using ConversionRunResult run = ConversionRun.Run(emitIr: true);
        DocumentIr ir = EmittedIr(run);

        run.Pdf.Length.ShouldBe(33_275, "the README's file size.");
        File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)).Length.ShouldBe(
            231_888,
            "the README's emitted-IR size — large for a 17-op page because the last op is FS-15 §9's "
            + "outlined watermark, which is the reason the README gives.");

        IrPage page = ir.Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(612.0);
        page.HeightPt.ShouldBe(792.0);
        page.Ops.Count.ShouldBe(17, "the README's op count for the page.");

        IrFont font = ir.Fonts.ShouldHaveSingleItem();
        font.Family.ShouldBe(FontResolver.LastResortFamily);
        font.Weight.ShouldBe(400);
        font.Italic.ShouldBeFalse();

        IrTextOp[] text = [.. page.Ops.OfType<IrTextOp>()];
        text.Length.ShouldBe(3, "one text op per cell.");
        text.SelectMany(static op => op.Glyphs.Select(static glyph => glyph.Gid))
            .Distinct()
            .Count()
            .ShouldBe(25, "the README's distinct-gid count.");
    }

    [Fact]
    public void Every_sheet_of_the_workbook_reaches_sheets_in_workbook_order()
    {
        using ConversionRunResult run = ConversionRun.Run();

        IReadOnlyList<SheetEntry> sheets = run.Report.Sheets;
        sheets.Select(static sheet => sheet.Index).ShouldBe([0]);
        sheets.ShouldHaveSingleItem().Printed.ShouldBeTrue();
    }

    [Fact]
    public void The_timings_are_the_governors_and_every_stage_that_ran_is_in_them()
    {
        Timings timings = Measured();

        timings.ParseMs.ShouldBeGreaterThan(0);
        timings.LayoutMs.ShouldBeGreaterThan(0);
        timings.RenderMs.ShouldBeGreaterThan(0);
        timings.TotalMs.ShouldBeGreaterThanOrEqualTo(
            timings.ParseMs + timings.LayoutMs + timings.RenderMs,
            "the three stage figures bracket three RunStage calls inside one run, so they cannot "
            + "sum past it.");
    }

    [Fact]
    public void An_unlicensed_run_carries_W9001_and_the_one_deviation_this_workbook_earns()
    {
        using ConversionRunResult run = ConversionRun.Run();

        // The fixture names Carlito directly rather than reaching it through FS-06 §3's Calibri
        // substitution, so there is no W5002 either — which is what makes "exactly one warning" a
        // statement about the licence and not about the fonts.
        run.Report.Warnings.Select(static warning => warning.Code)
            .ShouldBe([LicenseWarnings.NoLicenceFound]);
        run.Report.Result.Status.ShouldBe(ReportStatus.Warnings);
        run.Outcome.ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());

        // One thing feeds the FS-09 §4 ladder. Every cell of this
        // workbook is a text wider than column A; column A is the last column §4.2's trimming kept,
        // because nothing in B onwards is significant; so §8.8's walk has no neighbour inside the
        // print range to ask and §8.10 clips each cell at A's own right edge. FS-03 OPEN-46 is that
        // the widening question has never been measured, and FS-00 §3 R2 puts the answer here rather
        // than in a comment: the page really does print 'Normal fon' where the cell says more.
        FeatureEntry spill = run.Report.Features.ShouldHaveSingleItem();

        spill.Id.ShouldBe(Features.F_LAY_Spill);
        spill.Status.ShouldBe(FeatureStatus.Approximated);
        spill.Count.ShouldBe(3);
        spill.Locations.Select(static location => $"{location.Sheet}!{location.Ref}")
            .ShouldBe(["Metrics!A1", "Metrics!A2", "Metrics!A3"]);

        // Nothing else does: that single item is the whole list, so §3's convert-mode filter dropped
        // every `rendered` entry and nothing reached `unsupported` — which is what keeps this run off
        // exit 2. It does NOT keep it off exit 1: `approximated` and `warning` are one rung of the §4
        // ladder, so the run is exit 1 on the entry alone, and the distance from exit 0 is this clip.
        run.Report.Fonts.Substitutions.ShouldBeEmpty("the fixture names Carlito, not Calibri.");
        run.Report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void An_unlicensed_run_ends_every_page_with_FS_15_9s_watermark()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true);

        foreach (IrPage page in EmittedIr(run).Pages)
        {
            // FS-03 §12's layer 9 is appended last by the page assembly, and FS-15 §9 step 6 makes
            // it a fillPath. Asserted on the emitted IR because that is where the layer order is
            // observable — a content stream shows the operators, not which layer put them there.
            page.Ops[^1].ShouldBeOfType<IrFillPathOp>();
        }
    }

    [Fact]
    public void Emit_ir_writes_a_validator_clean_canonical_document_beside_the_pdf()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true);

        run.Output.FileNames().ShouldBe([ConversionRun.IrName, ConversionRun.DocumentName]);

        byte[] emitted = File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName));
        DocumentIr parsed = IrJson.ReadUtf8(emitted);

        IrValidator.Validate(parsed).IsValid.ShouldBeTrue(
            "FS-08 §7: --emit-ir writes only a document the validator accepts.");

        // FS-08 §6 makes IrJson the only serializer, so the emitted bytes are canonical exactly
        // when re-serializing what they parse to reproduces them.
        IrJson.WriteUtf8(parsed).ShouldBe(emitted);
    }

    [Fact]
    public void The_emitted_ir_describes_the_document_that_was_written()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true);

        DocumentIr ir = EmittedIr(run);
        ir.Meta.Deterministic.ShouldBeTrue();
        ir.Meta.SourceSha256.ShouldBe(run.Request.Input.Sha256);
        ir.Meta.EngineVersion.ShouldBe(RendlioBuild.Version);

        // FS-08 §3's meta.title is FS-10's --title verbatim, null included: the stem fallback is
        // FS-07 §9's and happens in the emitter's metadata, never in the IR.
        ir.Meta.Title.ShouldBeNull();
    }

    /// <summary>
    /// Refuses to compare any measured byte count against a build the measurement was not taken on.
    /// </summary>
    /// <remarks>
    /// FS-07 §9 puts the semantic version in every document's <c>Producer</c> and FS-08 §3 puts it
    /// in <c>meta.engineVersion</c>, so a release bump moves the PDF's digest, the PDF's length and
    /// the emitted IR's length without moving a single coordinate. Asserted <em>before</em> those
    /// three so the failure names that cause instead of leaving a hex or a byte count to be
    /// diagnosed; a bump re-measures all four constants together.
    /// </remarks>
    private static void RequireMeasuredVersion() =>
        RendlioBuild.Version.ShouldBe(
            DeterministicPdfEngineVersion,
            "the digest and the two byte counts in this class were measured at one engine version "
            + "and describe no other. Re-measure them and move the constants together.");

    /// <summary>The IR the run wrote beside its document.</summary>
    /// <param name="run">A run made with <c>emitIr: true</c>.</param>
    /// <returns>The parsed document.</returns>
    private static DocumentIr EmittedIr(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));

    /// <summary>The stage timings of a run, retried past a clock too coarse to see a stage.</summary>
    /// <returns>Timings whose three stage figures are all above zero.</returns>
    /// <remarks>
    /// <c>ResourceGovernor.Elapsed</c> is a monotonic counter and not a wall clock, so this
    /// is not a flake about the time of day — but a stage that finished inside one tick of the
    /// counter legitimately measures zero, and on a fast machine the parse of a 3.6 KB workbook can.
    /// Three attempts rather than one, because what the assertion is about is that each stage is
    /// <em>bracketed at all</em>: a stage whose delta is never taken measures zero on every attempt.
    /// </remarks>
    private static Timings Measured()
    {
        Timings timings = Timings.Zero;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            using ConversionRunResult run = ConversionRun.Run();
            timings = run.Report.Timings;
            if (timings.ParseMs > 0 && timings.LayoutMs > 0 && timings.RenderMs > 0)
            {
                return timings;
            }
        }

        return timings;
    }

    /// <summary>The Type0 font one <c>IrFont.Id</c> was embedded as.</summary>
    /// <param name="file">The produced file.</param>
    /// <param name="ir">The document that was played.</param>
    /// <param name="fontId">The IR font's id, which FS-08 §3 makes its index in <c>fonts[]</c>.</param>
    /// <returns>The Type0 font dictionary in that position.</returns>
    /// <remarks>
    /// <para>
    /// <b>By position, and that is an assertion rather than a convenience.</b> FS-07 §1 embeds every
    /// <c>fonts[]</c> entry "in array order, before any page", PdfSharp numbers objects in creation
    /// order and renumbers none (FS-07 §8.3, ADR-001 Addendum A arm 5), and
    /// <see cref="PdfFile.Objects"/> is in object-number order — so the <em>n</em>th Type0 font in
    /// the file is the <em>n</em>th entry of <c>fonts[]</c>, and a run that embedded them in another
    /// order fails the family comparison at the call site.
    /// </para>
    /// <para>
    /// The family-keyed lookup this replaced could not say that, and had a second failure of its
    /// own: <c>.Single(name.EndsWith("+" + family))</c> throws on a workbook whose regular and bold
    /// Carlito are two <c>IrFont</c>s of one family — a shape this fixture does not have and the next
    /// reader of this file may.
    /// </para>
    /// </remarks>
    private static PdfObject Type0For(PdfFile file, DocumentIr ir, int fontId)
    {
        IReadOnlyList<PdfObject> embedded = PdfFontObjects.Type0Fonts(file);
        embedded.Count.ShouldBe(
            ir.Fonts.Count,
            "FS-07 §1 embeds every fonts[] entry, in array order, before any page.");

        return embedded[fontId];
    }

    /// <summary>The gids one embedded font retained, read off its <c>/W</c> array.</summary>
    /// <param name="file">The produced file.</param>
    /// <param name="ir">The document that was played.</param>
    /// <param name="fontId">The IR font's id.</param>
    /// <returns>The retained set.</returns>
    private static HashSet<ushort> RetainedGids(PdfFile file, DocumentIr ir, int fontId)
    {
        PdfObject type0 = Type0For(file, ir, fontId);
        string widths = PdfFontObjects.ArrayText(PdfFontObjects.Descendant(file, type0), "/W");

        // `first [w1 w2 …]` runs, in ascending order (PdfEmbeddedFont.WidthsArray): the first gid of
        // each run plus one per width in it.
        HashSet<ushort> retained = [];
        foreach (Match run in Regex.Matches(widths, @"(\d+)\s*\[([^\]]*)\]", RegexOptions.None))
        {
            ushort first = ushort.Parse(run.Groups[1].Value, CultureInfo.InvariantCulture);
            int count = run.Groups[2].Value
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Length;

            for (int offset = 0; offset < count; offset++)
            {
                retained.Add((ushort)(first + offset));
            }
        }

        return retained;
    }
}
