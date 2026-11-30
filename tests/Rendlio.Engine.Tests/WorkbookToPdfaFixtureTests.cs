using System.Globalization;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Licensing;
using Rendlio.Render.Pdf;
using Rendlio.Render.Pdf.Tests;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>spec/fixtures/PDF/workbook-to-pdfa</c>: a workbook's bytes to a PDF/A-2b document through
/// <see cref="ConversionEngine.Convert"/> — FS-10 §2's <c>--format pdfa</c>, end to end.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this fixture is for, given that FS-07 §7 already has two.</b> <c>PDF/a2b-verapdf</c> and
/// <c>PDF/a2b-notdef-tofu</c> state a display list and assert what the emitter writes; neither can
/// show that a <em>workbook</em> reaches the profile at all, because neither has one. That is this
/// one's subject, and it is the claim RE-991 makes true: until this change
/// <c>WorkbookConversion</c> refused <c>pdfa</c> by name, and every PDF/A-2b document in the tree
/// was hand-built IR.
/// </para>
/// <para>
/// <b>The checklist rows below are the ones a whole conversion can reach.</b> Rows 1–4 are asserted
/// here over the produced file; rows 7–10 are unconditional in the emitter and
/// <c>Fs07PdfA2bChecklistTests</c> sweeps every fixture for them, this document included once it
/// reaches the artefact directory (see
/// <see cref="The_document_the_veraPDF_gate_validates_is_written_for_this_workbook"/>). Row 5 gets
/// both arms: this workbook's text resolves inside Carlito and substitutes nothing, which is the
/// control, and <c>LAY/wrap-dictionary-script</c>'s Thai does the opposite — the pair is what makes
/// W7002 reaching a report a fact rather than an inference.
/// </para>
/// <para>
/// The fixture's README carries the intent, the provenance and the numbers; this file is what makes
/// each of them falsifiable. Every assertion is over the <em>produced file</em> or the <em>sealed
/// report</em>, for <see cref="WorkbookToPdfFixtureTests"/>'s reason.
/// </para>
/// </remarks>
public sealed class WorkbookToPdfaFixtureTests
{
    /// <summary>This fixture's id.</summary>
    private const string Fixture = "PDF/workbook-to-pdfa";

    /// <summary>The fixture whose bytes this one's <c>input.xlsx</c> is a copy of.</summary>
    private const string SourceFixture = "TXT/metrics-default-row-height";

    /// <summary>
    /// A committed workbook whose text no bundled face can draw — FS-06 §2 bundles Carlito and
    /// Caladea and neither has a Thai <c>cmap</c> entry, so every one of its code points reaches the
    /// page as gid 0. The only workbook in the tree that reaches FS-07 §7 row 5's substitution.
    /// </summary>
    private const string NotdefWorkbook = "LAY/wrap-dictionary-script";

    /// <summary>
    /// The digest of the deterministic PDF/A-2b document, one constant both platforms assert
    /// against — <c>PDF/workbook-to-pdf</c>'s pattern, and FS-07 §8's cross-platform acceptance
    /// reduced to one workbook under the other profile.
    /// </summary>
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
    private const string DeterministicPdfaSha256 =
        "c52a500fb728d5298bd8b1715988463cbf0782c01410f78e8bca2aee19fd19ba";

    /// <summary>
    /// The engine version <see cref="DeterministicPdfaSha256"/> and the byte counts below were
    /// measured at.
    /// </summary>
    /// <remarks>
    /// FS-07 §9 makes <c>Producer</c> <c>Rendlio Sheets &lt;semver&gt;</c>, so the version is a
    /// string inside every document this pipeline writes and a release bump moves the digest without
    /// moving a single coordinate — and it moves it in the packet too, since FS-07 §7 row 2 makes
    /// <c>pdf:Producer</c> the same value. <see cref="RequireMeasuredVersion"/> is checked before
    /// the digest and the sizes so the failure names that cause.
    /// </remarks>
    private const string MeasuredEngineVersion = "1.0.0";

    /// <summary>
    /// The header a PDF/A-2b document opens with. <b>It is PDF 1.7's</b>: ISO 19005-2 is a profile
    /// <em>of</em> PDF 1.7 and constrains what may be in the file rather than what version it
    /// declares, so a conforming document and an ordinary one carry the same eight bytes and the
    /// conformance claim lives in the XMP packet (row 1). A test expecting a different header here
    /// would be asserting a rule ISO 19005-2 does not have.
    /// </summary>
    private const string Header = "%PDF-1.7";

    /// <summary>The produced PDF/A-2b document's size, at <see cref="MeasuredEngineVersion"/>.</summary>
    private const int PdfaByteCount = 33_464;

    /// <summary>
    /// The PDF 1.7 emission of the same workbook, which is <c>PDF/workbook-to-pdf</c>'s own pinned
    /// size — repeated here because the difference between the two is what this fixture publishes.
    /// </summary>
    private const int Pdf17ByteCount = 33_275;

    /// <summary>This fixture's committed workbook.</summary>
    private static string InputPath => Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");

    [Fact]
    public void The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is()
    {
        // spec/excel-verdicts.json carries this workbook's hash and evidence by pointing at
        // TXT/metrics-default-row-height's row, because they are the same file. Regenerating either
        // one therefore reds this named test rather than letting that hash go stale — the
        // arrangement PNG/cli-pages introduced and PDF/workbook-to-pdf copied.
        byte[] here = File.ReadAllBytes(InputPath);
        byte[] source = File.ReadAllBytes(Path.Combine(RepoPaths.Fixture(SourceFixture), "input.xlsx"));

        here.ShouldBe(source);
    }

    [Fact]
    public void A_workbook_becomes_one_PDF_A_2b_document_with_no_cli_involved()
    {
        using ConversionRunResult run = Pdfa();

        run.Outcome.Failure.ShouldBeNull(
            "FS-10 §2's `pdfa` reaches FS-07 §7's profile now; it was refused by name until RE-991.");
        run.Outcome.Outputs.ShouldHaveSingleItem()
            .ShouldBe(run.Output.PathTo(ConversionRun.DocumentName));
        run.Output.FileNames().ShouldBe([ConversionRun.DocumentName]);

        new PdfFile(run.Pdf).Header.ShouldBe(Header);
    }

    [Fact]
    public void Two_deterministic_runs_are_byte_identical()
    {
        // FS-07 §8's acceptance over the whole pipeline, on the arm that had never been driven from
        // a workbook: the packet is written at save time and spliced back in by
        // PdfBytes.ReplaceMetadataPacket, so a document id, an xref offset or a /Length that varied
        // between two runs would move this and nothing else in the suite.
        using ConversionRunResult first = Pdfa();
        using ConversionRunResult second = Pdfa();

        second.Pdf.ShouldBe(first.Pdf);
    }

    [Fact]
    public void The_deterministic_document_hashes_to_one_constant_on_every_platform()
    {
        RequireMeasuredVersion();

        using ConversionRunResult run = Pdfa();

        Convert.ToHexString(SHA256.HashData(run.Pdf)).ToLowerInvariant()
            .ShouldBe(
                DeterministicPdfaSha256,
                "FS-07 §8 cross-compares a deterministic emission between linux-x64 and win-x64, "
                + "and this fixture is that comparison for one workbook under PdfProfile.PdfA2b: "
                + "the Windows run and the Ubuntu run assert against this same constant.");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_whole_pipeline_writes_the_same_PdfA2b_document_under_any_current_culture(string culture)
    {
        RequireMeasuredVersion();

        // FS-00 §3 R4 over the composition, under the profile this change made reachable — the one
        // row of WorkbookToPdfFixtureTests' standard this class did not carry, on the same workbook.
        //
        // Most of what it covers is shared with the arm that class pins, and deliberately so: FS-07
        // §7 row 5's placeholder outlines are written by the same FillPath every shape goes through,
        // and the packet's two dates by the same PdfXmp.Instant. What this asserts is that the
        // sharing HOLDS. The day a pdfaid-only path formats a number or cases a name of its own,
        // this digest moves and the PDF 1.7 one does not — and that difference is the whole reason
        // the row is worth having under both profiles rather than under one.
        //
        // Each tag is hostile in a different way, for the reasons the sibling class states: de-DE
        // writes a comma where a PDF operand may only carry a dot, tr-TR lower-cases 'I' to a
        // dotless one, and ar-SA selects both Arabic-Indic digits and a Umm al-Qura year, so a date
        // formatted culture-sensitively lands in the wrong millennium rather than merely the wrong
        // shape.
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
            // assertion below would pass while testing nothing.
            ConversionRun.ReferenceDate.ToString("d", CultureInfo.CurrentCulture).ShouldNotBe(
                invariant,
                $"{culture} rendered a date exactly as the invariant culture does, so this host is "
                + "not applying culture data and this test is not exercising what it claims to.");

            using ConversionRunResult run = Pdfa();

            Convert.ToHexString(SHA256.HashData(run.Pdf)).ToLowerInvariant()
                .ShouldBe(
                    DeterministicPdfaSha256,
                    $"a `--format pdfa` run under {culture} wrote a different document from the one "
                    + "every other run of this fixture writes, so something between the workbook's "
                    + "bytes and the file read the ambient culture. FS-02 §1 forbids exactly that: "
                    + "a rendered page may not be a function of the host's locale.");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Row_1_the_produced_file_identifies_itself_as_PDF_A_2b_and_the_pdf_arm_does_not()
    {
        // FS-07 §7 row 1, over a workbook-derived document: the identification is written for
        // PdfA2b and for PdfA2b ONLY. Both halves, because the second is what stops the row passing
        // by writing pdfaid unconditionally — a PDF 1.7 file claiming `pdfaid:part 2` would be a
        // statement no validator was ever asked to check, and this pipeline is where a user's
        // --format now decides which of the two they get.
        using ConversionRunResult pdfa = Pdfa();
        using ConversionRunResult pdf17 = Pdf17();

        string packet = PdfMetadata.Packet(pdfa.Pdf);
        packet.ShouldContain("xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"");
        PdfMetadata.Element(packet, "pdfaid:part").ShouldBe("2");
        PdfMetadata.Element(packet, "pdfaid:conformance").ShouldBe("B");

        PdfMetadata.Packet(pdf17.Pdf).ShouldNotContain("pdfaid");
    }

    [Fact]
    public void Row_2_DocInfo_and_the_XMP_packet_agree_on_every_field_FS_07_9_names()
    {
        // FS-07 §7 row 2, read as a comparison of the two halves of the FILE rather than of the two
        // writers' inputs: both are generated from one PdfDocMeta by construction, and what a
        // reader of the document sees is these bytes. Decoded first — DocInfo has ISO 32000-1
        // §7.9.2.2's two spellings and the packet has one, which is PdfMetadata.DocInfoText's whole
        // subject.
        using ConversionRunResult run = Pdfa();

        var file = new PdfFile(run.Pdf);
        string packet = PdfMetadata.Packet(file);

        string producer = $"{EngineInfo.Name} {RendlioBuild.Version}";
        PdfMetadata.DocInfoText(file.Info.Body, "/Producer").ShouldBe(producer);
        PdfMetadata.Element(packet, "pdf:Producer").ShouldBe(producer);

        PdfMetadata.DocInfoText(file.Info.Body, "/Creator").ShouldBe(EngineInfo.Name);
        PdfMetadata.Element(packet, "xmp:CreatorTool").ShouldBe(EngineInfo.Name);

        // FS-07 §8.1's pinned instant, in all four places it reaches, and this is the one assertion
        // in the class that would catch the two date writers drifting apart. The DocInfo half is
        // PdfDates' own spelling; the packet half is compared as an INSTANT rather than as a
        // string, parsed by System.DateTimeOffset — ISO 16684-1 §8.2.3 makes an XMP date ISO 8601,
        // and the platform parser shares no code with the writer, so this checks the value row 2 is
        // about rather than agreeing with the emitter about how to spell it.
        string pdfInstant = PdfDates.Format(PdfDates.DeterministicInstant);
        PdfMetadata.DocInfoText(file.Info.Body, "/CreationDate").ShouldBe(pdfInstant);
        PdfMetadata.DocInfoText(file.Info.Body, "/ModDate").ShouldBe(pdfInstant);

        foreach (string element in new[] { "xmp:CreateDate", "xmp:ModifyDate" })
        {
            string written = PdfMetadata.Element(packet, element)
                .ShouldNotBeNull($"the packet carries no <{element}>.");

            DateTimeOffset.Parse(written, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                .ShouldBe(
                    PdfDates.DeterministicInstant,
                    $"{element} and DocInfo describe the same instant (FS-07 §7 row 2), which is "
                    + "FS-07 §8.1's pinned one for a --deterministic run.");
        }

        // FS-07 §9's Title rule 2 — the input file name's stem — in both halves. This fixture's IR
        // carries no title of its own, so a run that passed no --title is in that arm; the run below
        // is in rule 1's, and the row is that DocInfo and the packet are in the SAME arm.
        string stem = Path.GetFileNameWithoutExtension(InputPath);
        PdfMetadata.DocInfoText(file.Info.Body, "/Title").ShouldBe(stem);
        PdfMetadata.Unescape(PdfMetadata.Element(packet, "rdf:li")!).ShouldBe(stem);
    }

    [Fact]
    public void Row_2_a_title_the_run_asked_for_reaches_both_halves()
    {
        // The other arm of the row, driven from FS-10 §2's --title through the whole pipeline rather
        // than by handing a PdfDocMeta to the emitter: the value travels RenderOptions -> IrMeta ->
        // PdfDocMeta, and a stage that dropped it would leave the two halves agreeing on the wrong
        // thing. `&` is in the string because DocInfo takes it raw and the packet has to escape it,
        // which is the one way the two spellings can disagree by this front's own hand.
        const string Title = "Q3 figures & notes";

        using ConversionRunResult run = Pdfa(title: Title);

        var file = new PdfFile(run.Pdf);
        string packet = PdfMetadata.Packet(file);

        PdfMetadata.DocInfoText(file.Info.Body, "/Title").ShouldBe(Title);
        PdfMetadata.Unescape(PdfMetadata.Element(packet, "rdf:li")!).ShouldBe(Title);
        packet.ShouldContain("Q3 figures &amp; notes");
    }

    [Fact]
    public void Row_3_the_catalog_names_one_GTS_PDFA1_output_intent_carrying_the_bundled_sRGB_profile()
    {
        // FS-07 §7 row 3. ISO 19005-2 admits a single output intent and veraPDF fails a second, so
        // the array's LENGTH is half the assertion and the object it names is the other half.
        using ConversionRunResult run = Pdfa();

        var file = new PdfFile(run.Pdf);
        int[] intents = PdfMetadata.ArrayReferences(file.Catalog.Body, "/OutputIntents");
        PdfObject intent = file.Object(intents.ShouldHaveSingleItem());

        intent.Type.ShouldBe("OutputIntent");
        PdfFontObjects.NameValue(intent, "/S").ShouldBe("GTS_PDFA1");
        PdfFile.LiteralString(intent.Body, "/OutputConditionIdentifier").ShouldBe("sRGB IEC61966-2.1");

        // The profile behind it, compared against the vendored asset ON DISK rather than against
        // the embedded resource the emitter read: the two routes to those bytes are independent, so
        // this fails if the stream stops being the bundled profile AND if the embedded copy stops
        // being the vendored file. Inflated with the platform decoder, which shares no code with
        // FS-07 §8.4's encoder that wrote the stream.
        PdfObject destination = PdfFontObjects.Referenced(file, intent, "/DestOutputProfile");
        PdfFontObjects.Inflated(file, destination).ShouldBe(BundledProfileBytes());
        PdfFontObjects.Integer(destination, "/N").ShouldBe(3);
        PdfFontObjects.NameValue(destination, "/Alternate").ShouldBe("DeviceRGB");
    }

    [Fact]
    public void Row_4_every_font_the_document_declares_is_embedded_and_carries_a_subset_tag()
    {
        // FS-07 §7 row 4 over a workbook's own faces. Positionally rather than by family, for the
        // reason WorkbookToPdfFixtureTests gives: a family-keyed lookup makes the tag assertion a
        // tautology and throws on the first workbook with two IrFonts of one family.
        using ConversionRunResult run = Pdfa(emitIr: true);

        DocumentIr ir = EmittedIr(run);
        var file = new PdfFile(run.Pdf);

        ir.Fonts.ShouldNotBeEmpty("the fixture's cells carry text, so LAYOUT resolved at least one face.");

        IReadOnlyList<PdfObject> embedded = PdfFontObjects.Type0Fonts(file);
        embedded.Count.ShouldBe(
            ir.Fonts.Count,
            "FS-07 §1 embeds every fonts[] entry, in array order, before any page.");

        for (int fontId = 0; fontId < ir.Fonts.Count; fontId++)
        {
            IrFont font = ir.Fonts[fontId];
            PdfObject type0 = embedded[fontId];
            string baseFont = PdfFontObjects.NameValue(type0, "/BaseFont");

            string[] halves = baseFont.Split('+');
            halves.Length.ShouldBe(2, $"FS-06 §11.5's name is TAG+Family; '{baseFont}' is not.");
            halves[1].ShouldBe(
                font.Family,
                $"IR font {fontId.ToString(CultureInfo.InvariantCulture)} declares "
                + $"'{font.Family}' and the embedded font in that position names '{halves[1]}'.");
            halves[0].Length.ShouldBe(6, $"FS-06 §11.5's tag is six letters; '{baseFont}' is not.");

            // "Embedded" is the row's word and the descriptor is where it is true or false: a face
            // named and not carried would leave a reader to find it, which is the failure row 4
            // exists to prevent. The three names agree because FS-06 §11.5's tag is one face's.
            PdfObject descendant = PdfFontObjects.Descendant(file, type0);
            PdfObject descriptor = PdfFontObjects.Referenced(file, descendant, "/FontDescriptor");
            PdfObject program = PdfFontObjects.Referenced(file, descriptor, "/FontFile2");

            program.HasStream.ShouldBeTrue("the /FontFile2 object carries no stream.");
            PdfFontObjects.Inflated(file, program).Length.ShouldBeGreaterThan(0);
            PdfFontObjects.NameValue(descendant, "/BaseFont").ShouldBe(baseFont);
            PdfFontObjects.NameValue(descriptor, "/FontName").ShouldBe(baseFont);

            // ISO 19005-2 §6.2.11.4 admits one font program per descriptor, so a second key would
            // be a second program for the same face.
            descriptor.Body.ShouldNotContain("/FontFile3");
        }
    }

    [Fact]
    public void Row_5_this_workbooks_text_reaches_no_missing_glyph_so_nothing_is_substituted()
    {
        // The control arm, and it is stated rather than left implicit: this workbook's three cells
        // are Latin text in Carlito, which covers every one of their code points, so FS-07 §7 row 5
        // has nothing to do here and the report carries no W7002. That is what makes the sibling
        // test below evidence — a pair where one arm raises the code and the other does not.
        using ConversionRunResult run = Pdfa();

        run.Report.Warnings.Select(static warning => warning.Code)
            .ShouldNotContain(PdfWarnings.NotdefSubstituted);
        run.Report.Warnings.Select(static warning => warning.Code)
            .ShouldNotContain(PdfWarnings.NotdefOutlineUnavailable);
    }

    [Fact]
    public void Row_5_a_workbook_whose_text_no_face_can_draw_raises_W7002_under_pdfa_and_not_under_pdf()
    {
        // FS-07 §7 row 5's report half, end to end, and the assertion that keeps
        // PdfNotdefPlaceholders.Record from being dead code: the emitter has counted substitutions
        // since RE-691 and NOTHING called the recorder, because the counts are non-zero only under
        // PdfA2b and no pipeline could reach that profile. This change is what reaches it.
        //
        // LAY/wrap-dictionary-script is the one committed workbook whose text no bundled face
        // covers (FS-06 §2 bundles Carlito and Caladea; neither has a Thai cmap entry), so its cells
        // reach the page as gid 0 and PdfA2b draws each one's outline instead of showing it.
        string input = Path.Combine(RepoPaths.Fixture(NotdefWorkbook), "input.xlsx");

        using ConversionRunResult pdfa = ConversionRun.Run(
            ConversionRun.Options(format: OutputFormat.PdfA),
            path: input);
        using ConversionRunResult pdf17 = ConversionRun.Run(
            ConversionRun.Options(format: OutputFormat.Pdf),
            path: input);

        pdfa.Outcome.Failure.ShouldBeNull();
        pdf17.Outcome.Failure.ShouldBeNull();

        // The control arm is the point: under Pdf17 gid 0 is shown like any other glyph, nothing is
        // substituted, and the same code being absent there is what says W7002 is about the profile
        // rather than about the workbook.
        pdfa.Report.Warnings.Select(static warning => warning.Code)
            .ShouldContain(PdfWarnings.NotdefSubstituted);
        pdf17.Report.Warnings.Select(static warning => warning.Code)
            .ShouldNotContain(PdfWarnings.NotdefSubstituted);

        // FS-07 §7 row 5 is `info`, not a deviation from what the page draws: both back-ends draw
        // one geometry for a missing glyph, so the page a viewer opens is the page the display list
        // asked for and FS-09 §4's ladder is not moved by it.
        pdfa.Report.Warnings.Single(static warning => warning.Code == PdfWarnings.NotdefSubstituted)
            .Severity.ShouldBe(WarningSeverity.Info);

        // And the substitution costs ink rather than being free: the outlines are path ops, so the
        // PdfA2b document is materially larger than the Pdf17 one over the same display list.
        pdfa.Pdf.Length.ShouldBeGreaterThan(pdf17.Pdf.Length);
    }

    [Fact]
    public void The_profile_is_an_emitter_decision_so_both_arms_emit_one_display_list()
    {
        // FS-07 §7's own shape: the profile decides what the EMITTER writes and nothing upstream of
        // it, so a workbook converted twice under the two formats produces one display list. The
        // canonical bytes are what FS-08 §6 makes comparable, and this is the assertion that would
        // catch --format leaking back into LAYOUT or into the text stage.
        using ConversionRunResult pdfa = Pdfa(emitIr: true);
        using ConversionRunResult pdf17 = Pdf17(emitIr: true);

        File.ReadAllBytes(pdfa.Output.PathTo(ConversionRun.IrName))
            .ShouldBe(File.ReadAllBytes(pdf17.Output.PathTo(ConversionRun.IrName)));
    }

    [Fact]
    public void The_pdf_arm_of_this_workbook_is_the_document_PDF_workbook_to_pdf_pins()
    {
        RequireMeasuredVersion();

        // The two fixtures' inputs are one file, so their Pdf17 emissions are one document — and
        // that is worth an assertion rather than a remark: it is what says RE-991 changed which
        // profile `pdfa` selects and changed nothing about the PDF 1.7 path. A regression there
        // would otherwise show up only as PDF/workbook-to-pdf's own digest moving, in a different
        // class, with no line naming this change as the cause.
        using ConversionRunResult run = Pdf17();

        run.Pdf.Length.ShouldBe(Pdf17ByteCount);
        Convert.ToHexString(SHA256.HashData(run.Pdf)).ToLowerInvariant()
            .ShouldBe(
                "2e8637417e0c31ac7b2762a1beecb757e029333544dc4eeb2703b12288a7f1c7",
                "PDF/workbook-to-pdf's pinned digest, over the same bytes: the two fixtures' inputs "
                + "are one file and `--format pdf` is unchanged by this fixture's existence.");
    }

    [Fact]
    public void An_unlicensed_run_carries_W9001_and_the_same_one_deviation_the_pdf_arm_records()
    {
        using ConversionRunResult run = Pdfa();

        // The same arithmetic PDF/workbook-to-pdf publishes, under the other profile — which is the
        // claim worth pinning here: selecting PDF/A-2b costs this workbook no warning and no entry
        // of its own. FS-09 §3 filters `rendered` occurrences in convert mode, so a substituted
        // glyph would show up as W7002 alone; there is none (row 5's control above).
        ReportWarning warning = run.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(LicenseWarnings.NoLicenceFound);

        // The severity too, because the README's warnings row publishes it and because it is what
        // the FS-09 §4 ladder reads.
        warning.Severity.ShouldBe(WarningSeverity.Warn);

        run.Report.Result.Status.ShouldBe(ReportStatus.Warnings);
        run.Outcome.ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());

        // The one entry is the layout stage's and arrives identically under both profiles: all three
        // cells are wider than column A, column A is the last column §4.2 kept, and FS-03 OPEN-46
        // has never been measured — so §8.10's clip at A's right edge is recorded rather than
        // assumed. Pinned here as well as on the pdf arm because "the profile adds nothing" is a
        // claim about this list and not only about the warnings.
        FeatureEntry spill = run.Report.Features.ShouldHaveSingleItem();

        spill.Id.ShouldBe(Features.F_LAY_Spill);
        spill.Status.ShouldBe(FeatureStatus.Approximated);
        spill.Count.ShouldBe(3);
        spill.Locations.Select(static location => $"{location.Sheet}!{location.Ref}")
            .ShouldBe(["Metrics!A1", "Metrics!A2", "Metrics!A3"]);

        run.Report.Fonts.Substitutions.ShouldBeEmpty("the fixture names Carlito, not Calibri.");
        run.Report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void The_document_the_veraPDF_gate_validates_is_written_for_this_workbook()
    {
        // FS-07 §7's acceptance row — "veraPDF runs on every PdfA2b fixture … zero failed rules" —
        // has been measured over hand-built display lists only. This is what puts a workbook-derived
        // document in front of the same validator: tools/verapdf-gate recurses artifacts/pdf-a2b/
        // and validates every *.pdf under it, so a document written anywhere below that root is in
        // the gate's input set by the act of existing.
        //
        // A SUBDIRECTORY of its own, and that is the whole arrangement rather than a detail.
        // Fs07PdfA2bChecklistTests clears artifacts/pdf-a2b/<tfm>/ and then asserts its exact
        // contents; both of those calls are top-directory-only, so a document under a sibling
        // directory can neither be deleted by that clear nor break that equality — which matters
        // because the two assemblies run concurrently under `dotnet test rendlio.sln` and a shared
        // directory would make either outcome a race. tools/verapdf-gate/README.md §"Where the
        // documents come from" states the same arrangement from the gate's side.
        string directory = ArtifactDirectory();

        // Materialised before the first delete, which is the whole reason for the ToArray:
        // EnumerateFiles is lazy over FindNextFile, and deleting out of a directory that is still
        // being walked is implementation-defined. PdfEmission.ClearArtifacts does the same, and
        // this is a copy of its shape rather than a copy of its outcome.
        foreach (string stale in Directory.EnumerateFiles(directory, "*.pdf").ToArray())
        {
            // Nothing between two runs clears artifacts/ — `dotnet test` adds to it — so this
            // directory is emptied here for the reason PdfEmission.ClearArtifacts gives: a renamed
            // fixture would otherwise leave a document the gate kept validating forever.
            File.Delete(stale);
        }

        using ConversionRunResult run = Pdfa();
        string path = Path.Combine(directory, Fixture.Replace('/', '-') + ".pdf");
        File.WriteAllBytes(path, run.Pdf);

        // Asserted through the gate's OWN discovery rule rather than by trusting the path: a
        // recursive sweep for *.pdf under artifacts/pdf-a2b is what verapdf-gate.ps1 does, so this
        // fails if the arrangement above ever stops holding — including if a future change makes
        // the sibling clear recursive.
        string root = Path.Combine(RepoPaths.Root, "artifacts", PdfA2bArtifacts);
        Directory.EnumerateFiles(root, "*.pdf", SearchOption.AllDirectories)
            .ShouldContain(path);

        new FileInfo(path).Length.ShouldBe(run.Pdf.Length);
    }

    [Fact]
    public void Every_number_the_README_publishes_as_ground_truth_is_the_one_this_run_produces()
    {
        // The README's "Ground truth" table says outright that none of its values is a
        // transcription nothing checks. This is what makes that sentence true — the row that keeps
        // that section honest, as PDF/workbook-to-pdf's own class has one.
        RequireMeasuredVersion();

        using ConversionRunResult pdfa = Pdfa(emitIr: true);
        using ConversionRunResult pdf17 = Pdf17();

        pdfa.Pdf.Length.ShouldBe(PdfaByteCount, "the README's file size.");
        pdf17.Pdf.Length.ShouldBe(Pdf17ByteCount, "the README's PDF 1.7 comparison.");
        (pdfa.Pdf.Length - pdf17.Pdf.Length).ShouldBe(
            189,
            "the README's cost of the profile: one rdf:Description in the packet, and nothing on "
            + "the page — this workbook substitutes no glyph, so row 5 adds no path ops.");

        pdfa.Report.PageCount.ShouldBe(1, "the fixture is three text cells on one sheet.");

        // Both sub-values of the README's `sheets[]` row, not just the index: the row publishes
        // `printed: true`, and an index-only assertion would let that cell be edited to `false`
        // without reddening anything. The sibling class holds the same workbook's PDF 1.7 arm to
        // both, so this is the standard this fixture already lives under.
        SheetEntry sheet = pdfa.Report.Sheets.ShouldHaveSingleItem();
        sheet.Index.ShouldBe(0);
        sheet.Printed.ShouldBeTrue();

        DocumentIr ir = EmittedIr(pdfa);
        IrPage page = ir.Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(612.0);
        page.HeightPt.ShouldBe(792.0);
        page.Ops.Count.ShouldBe(17, "the README's op count for the page.");
        ir.Fonts.ShouldHaveSingleItem().Family.ShouldBe("Carlito");

        PdfMetadata.Packet(pdfa.Pdf).Length.ShouldBe(1_287, "the README's XMP packet size.");
    }

    /// <summary>The directory under <c>artifacts/</c> the veraPDF gate recurses.</summary>
    private const string PdfA2bArtifacts = "pdf-a2b";

    /// <summary>One PDF/A-2b run of this fixture's workbook.</summary>
    /// <param name="emitIr">Whether to ask for FS-10 §2's <c>--emit-ir</c> beside the document.</param>
    /// <param name="title">FS-10 §2's <c>--title</c>, or <see langword="null"/> for a run that passed none.</param>
    /// <returns>The run. The caller disposes it.</returns>
    private static ConversionRunResult Pdfa(bool emitIr = false, string? title = null) =>
        ConversionRun.Run(
            ConversionRun.Options(format: OutputFormat.PdfA, title: title),
            emitIr,
            InputPath);

    /// <summary>The PDF 1.7 run of the same workbook — every row 1/row 5 claim's control arm.</summary>
    /// <param name="emitIr">Whether to ask for FS-10 §2's <c>--emit-ir</c> beside the document.</param>
    /// <returns>The run. The caller disposes it.</returns>
    private static ConversionRunResult Pdf17(bool emitIr = false) =>
        ConversionRun.Run(ConversionRun.Options(format: OutputFormat.Pdf), emitIr, InputPath);

    /// <summary>
    /// This assembly's directory under <c>artifacts/pdf-a2b/</c>, created — a sibling of the
    /// per-framework ones <c>PdfEmission.ArtifactDirectory</c> writes, never one of them.
    /// </summary>
    /// <returns>The directory, created.</returns>
    /// <remarks>
    /// The framework segment comes off <see cref="AppContext.BaseDirectory"/>'s last component,
    /// which is the target framework because FS-00 §5 pins <c>Platform</c> to <c>AnyCPU</c> and the
    /// output tree is therefore always <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/</c>. Derived rather
    /// than written down so that a second target framework on this test project gets its own
    /// directory instead of racing this one for a file name.
    /// </remarks>
    private static string ArtifactDirectory()
    {
        string framework = Path.GetFileName(
            Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));

        string directory = Path.Combine(
            RepoPaths.Root,
            "artifacts",
            PdfA2bArtifacts,
            "engine-" + framework);

        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// The bundled sRGB profile, read from the vendored file rather than from the assembly that
    /// embedded it.
    /// </summary>
    /// <returns>The 736 bytes <c>src/Rendlio.Render.Pdf/Assets/manifest.json</c> records.</returns>
    private static byte[] BundledProfileBytes() =>
        File.ReadAllBytes(Path.Combine(
            RepoPaths.Root,
            "src",
            "Rendlio.Render.Pdf",
            "Assets",
            "Icc",
            "sRGB-v2-magic.icc"));

    /// <summary>Refuses the pinned numbers on a build they were not measured at.</summary>
    private static void RequireMeasuredVersion() =>
        RendlioBuild.Version.ShouldBe(
            MeasuredEngineVersion,
            "the digest and the byte counts in this class were measured at one engine version and "
            + "describe no other: FS-07 §9 puts the semantic version in Producer, and FS-07 §7 row "
            + "2 puts the same string in the packet. Re-measure them and move the constants "
            + "together.");

    /// <summary>The IR the run wrote beside its document.</summary>
    /// <param name="run">A run made with <c>emitIr: true</c>.</param>
    /// <returns>The parsed document.</returns>
    private static DocumentIr EmittedIr(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
}
