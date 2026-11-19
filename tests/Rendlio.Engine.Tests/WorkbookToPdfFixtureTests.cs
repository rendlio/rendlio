using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Licensing;
using Rendlio.Render.Pdf;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;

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
    private const string DeterministicPdfSha256 =
        "cd966a067352179bf083cfebb1eb9186a78bb716dac175cb4a3e772d9cf6dd2c";

    /// <summary>
    /// The engine version <see cref="DeterministicPdfSha256"/> was measured at, and the one thing
    /// about that digest a reader would not guess.
    /// </summary>
    /// <remarks>
    /// FS-07 §9 makes <c>Producer</c> <c>Rendlio Sheets &lt;semver&gt;</c>, so the version is a
    /// string inside every document this pipeline writes and a release bump moves the digest without
    /// moving a single coordinate. Checked <em>before</em> the digest so the failure names that
    /// cause instead of leaving a hex mismatch to be diagnosed; a bump re-measures the constant and
    /// changes both lines together. Nothing else this build carries reaches the file: the release
    /// date, the commit and <c>meta.engineVersion</c> are in the report and the IR, not in the PDF.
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
        RendlioBuild.Version.ShouldBe(
            DeterministicPdfEngineVersion,
            "FS-07 §9 puts the version in the document's Producer, so the digest below was measured "
            + "at one version and describes no other. Re-measure it and move both constants.");

        using ConversionRunResult run = ConversionRun.Run();

        Convert.ToHexString(SHA256.HashData(run.Pdf)).ToLowerInvariant()
            .ShouldBe(
                DeterministicPdfSha256,
                "FS-07 §8 cross-compares a deterministic emission between linux-x64 and win-x64, "
                + "and this fixture is that comparison for one workbook: the Windows run and the "
                + "Ubuntu run assert against this same constant.");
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
        PdfFontObjects.Type0Fonts(file).Count.ShouldBe(
            ir.Fonts.Count,
            "FS-07 §1 embeds every fonts[] entry, in array order, before any page.");

        foreach (IrFont font in ir.Fonts)
        {
            // FS-06 §11.5's TAG+Family: six upper-case letters, a plus, and the family the IR
            // declares. Asserting the shape rather than the tag itself — the tag is content-derived
            // and FS-06 owns its derivation; what this fixture is about is that the engine carried
            // one over the seam at all.
            PdfFontObjects.Type0Fonts(file)
                .Select(static type0 => PdfFontObjects.NameValue(type0, "/BaseFont"))
                .ShouldContain($"{SubsetTagOf(file, font.Family)}+{font.Family}");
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
            HashSet<ushort> retained = RetainedGids(file, ir.Fonts[fontId]);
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
    public void An_unlicensed_run_carries_W9001_and_nothing_else()
    {
        using ConversionRunResult run = ConversionRun.Run();

        // The fixture names Carlito directly rather than reaching it through FS-06 §3's Calibri
        // substitution, so there is no W5002 either — which is what makes "exactly one warning" a
        // statement about the licence and not about the fonts. FS-15 §12's W9001 is the only thing
        // between this run and the ladder's exit 0.
        run.Report.Warnings.Select(static warning => warning.Code)
            .ShouldBe([LicenseWarnings.NoLicenceFound]);
        run.Report.Result.Status.ShouldBe(ReportStatus.Warnings);
        run.Outcome.ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());

        // And nothing else feeds the FS-09 §4 ladder: no entry is `approximated` or `unsupported`,
        // and §3's convert-mode filter drops the `rendered` ones, so the run's whole distance from
        // exit 0 is that one warning. That is the arithmetic — this workbook renders faithfully, and
        // the only thing a licence would change is the exit code.
        run.Report.Features.ShouldBeEmpty();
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

    /// <summary>The subset tag the emitter wrote for one family.</summary>
    /// <param name="file">The produced file.</param>
    /// <param name="family">The IR font's family.</param>
    /// <returns>The six-letter tag.</returns>
    private static string SubsetTagOf(PdfFile file, string family)
    {
        string suffix = "+" + family;
        string name = PdfFontObjects.Type0Fonts(file)
            .Select(type0 => PdfFontObjects.NameValue(type0, "/BaseFont"))
            .Single(candidate => candidate.EndsWith(suffix, StringComparison.Ordinal));

        string tag = name[..^suffix.Length];
        tag.Length.ShouldBe(6, $"FS-06 §11.5's tag is six letters; '{name}' carries '{tag}'.");
        tag.All(static letter => letter is >= 'A' and <= 'Z')
            .ShouldBeTrue($"FS-06 §11.5's tag is six upper-case letters; '{tag}' is not.");
        return tag;
    }

    /// <summary>The gids one embedded font retained, read off its <c>/W</c> array.</summary>
    /// <param name="file">The produced file.</param>
    /// <param name="font">The IR font.</param>
    /// <returns>The retained set.</returns>
    private static HashSet<ushort> RetainedGids(PdfFile file, IrFont font)
    {
        PdfObject type0 = PdfFontObjects.Type0Fonts(file)
            .Single(candidate => PdfFontObjects.NameValue(candidate, "/BaseFont")
                .EndsWith("+" + font.Family, StringComparison.Ordinal));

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
