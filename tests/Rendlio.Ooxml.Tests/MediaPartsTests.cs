using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §2.1's media table at the graph stage: which arm a media part falls in, what the two arms
/// this stage owns report, the two it leaves to the images module, and the two boundaries it
/// deliberately does not cross.
/// </summary>
/// <remarks>
/// <para><b>Every media part here is the ASCII string <c>not-an-image</c>.</b> The stage classifies
/// from what the package <em>declares</em> — <c>[Content_Types].xml</c> first, the part-name
/// extension second — and never opens the part (§1.2 rule 3). A fixture whose bytes are plainly not
/// an image is the assertion that says so: if any of these tests started depending on a decoder,
/// they would all fail at once rather than quietly start reading media.</para>
/// <para>The committed packages <c>IMG/raster-transcode</c> and <c>IMG/vector-metafile</c> carry the
/// real formats and are asserted in <see cref="ImageFixtureTests"/>. What they cannot show is the
/// shapes a hand-authored fixture would have to be invented for: a pass-through payload, a
/// worksheet-sourced background, one part two drawings embed, a dangling relationship, and a
/// content type §2.1 does not name.</para>
/// <para><b>The boundary tests drive a metafile or an unnamed format, never a raster.</b> Since
/// RE-1253 this stage is silent about a raster whatever its source — the images module transcodes
/// it and speaks for it — so a silence driven with a BMP would be the raster arm's doing and could
/// not be the filter's. A metafile still reports from here, so its silence is the one that
/// measures a boundary.</para>
/// </remarks>
public sealed class MediaPartsTests
{
    private const string NotAnImage = "not-an-image";

    /// <summary>Declared content type, part name, and the arm §2.1 puts them in.</summary>
    public static TheoryData<string?, string, MediaFormat, string> Classifications => new()
    {
        // The declared type decides, and the codec token is the format's short name rather than
        // the media type — it is what W4102/W4103 read best with.
        { "image/png", "xl/media/image1.png", MediaFormat.PassThrough, "png" },
        { "image/jpeg", "xl/media/image1.jpeg", MediaFormat.PassThrough, "jpeg" },
        { "image/bmp", "xl/media/image1.bmp", MediaFormat.Raster, "bmp" },
        { "image/gif", "xl/media/image2.gif", MediaFormat.Raster, "gif" },
        { "image/tiff", "xl/media/image3.tif", MediaFormat.Raster, "tiff" },
        { "image/x-emf", "xl/media/image1.emf", MediaFormat.Metafile, "emf" },
        { "image/x-wmf", "xl/media/image2.wmf", MediaFormat.Metafile, "wmf" },

        // A media type is case-insensitive (RFC 2045 §5.1), and these are pure ASCII.
        { "IMAGE/BMP", "xl/media/image1.bmp", MediaFormat.Raster, "bmp" },
        { " image/bmp ", "xl/media/image1.bmp", MediaFormat.Raster, "bmp" },

        // No declaration at all: the extension is what a sniffer has before it opens a byte.
        { null, "xl/media/image1.bmp", MediaFormat.Raster, "bmp" },
        { null, "xl/media/logo.JPG", MediaFormat.PassThrough, "jpeg" },
        { null, "xl/media/image1.tiff", MediaFormat.Raster, "tiff" },
        { null, "xl/media/image1.wmf", MediaFormat.Metafile, "wmf" },

        // A declaration this module does not know, over an extension it does: the extension is
        // read as the second source rather than the type being trusted blindly.
        { "application/octet-stream", "xl/media/image1.emf", MediaFormat.Metafile, "emf" },

        // §2.1.1's SVG arm (RE-1254): by declaration, by extension when the package declares
        // nothing, and by extension over a declaration this module does not know — the same two
        // sources, in the same order, as every other arm.
        { "image/svg+xml", "xl/media/image1.svg", MediaFormat.Svg, "svg" },
        { "IMAGE/SVG+XML", "xl/media/image1.svg", MediaFormat.Svg, "svg" },
        { null, "xl/media/logo.SVG", MediaFormat.Svg, "svg" },
        { "application/octet-stream", "xl/media/image1.svg", MediaFormat.Svg, "svg" },

        // Neither resolves. The token is the declared type — the fact the file actually stated —
        // then the extension, then the placeholder. §2.1's last row: FS-01 OPEN-38 (a)'s residual,
        // which F-IMG-transcode's widened title carries.
        { null, "xl/media/image1.webp", MediaFormat.Unrecognised, "webp" },
        { "image/webp", "xl/media/image1.webp", MediaFormat.Unrecognised, "image/webp" },
        { null, "xl/media/image1", MediaFormat.Unrecognised, MediaParts.UnknownCodec },
        { "", "xl/media/image1", MediaFormat.Unrecognised, MediaParts.UnknownCodec },

        // The extension is the last dot in the last *segment*: "xl/v1.2/image" has none, and
        // searching the whole name would read "2/image" as one.
        { null, "xl/v1.2/image", MediaFormat.Unrecognised, MediaParts.UnknownCodec },
    };

    /// <summary>Part name, declared type, and the code and id that part reports under.</summary>
    public static TheoryData<string, string, string, string> ReportedArms => new()
    {
        {
            "xl/media/image1.emf", "image/x-emf",
            ParseWarnings.MetafileNotRendered, Features.F_IMG_Metafile
        },
        {
            // OPEN-38 (a)'s residual: reported under the raster arm rather than left silent, and
            // under F-IMG-transcode, whose title — "non-pass-through image payloads" — is the row
            // the closure chose over minting a sibling for a case no file in the corpus produces.
            "xl/media/image1.webp", "image/webp",
            ParseWarnings.MediaNotRendered, Features.F_IMG_Transcode
        },
    };

    [Theory]
    [MemberData(nameof(Classifications))]
    public void The_declared_format_decides_the_arm(
        string? contentType,
        string partName,
        MediaFormat format,
        string codec)
    {
        MediaParts.Classify(contentType, partName).ShouldBe((format, codec));
    }

    [Fact]
    public void Classify_refuses_a_null_part_name()
    {
        // The content type is legitimately null — a package need declare nothing for a part — and
        // the part name never is, because it is what the graph found the part by.
        Should.Throw<ArgumentNullException>(() => MediaParts.Classify("image/bmp", null!));
        Should.NotThrow(() => MediaParts.Classify(null, "xl/media/image1.bmp"));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Both_tables_are_read_ordinally_whatever_the_current_culture(string culture)
    {
        // The theory above only ever runs under the machine's own locale, so a culture-sensitive
        // comparer creeping into either table would reach `main` green and then misclassify a
        // package on one locale and nowhere else — the hardest shape of this bug to find from a
        // bug report, because the same bytes classify correctly on the reporter's colleague's
        // machine.
        //
        // `I` is the character that separates the two comparers: tr-TR folds `I` to the dotless
        // `ı` and `i` to `İ`, so `IMAGE/BMP` and `image/bmp` are the same string ordinally and
        // different strings culturally. RFC 2045 §5.1 makes a media type case-insensitive, and an
        // extension is matched the same way, so ordinal is the reading and this pins it.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // The content-type table. The part name's own extension is one neither table holds,
            // so a miss here falls all the way to Unrecognised rather than being caught by the
            // fallback and passing for the wrong reason.
            MediaParts.Classify("IMAGE/BMP", "xl/media/image1.dat")
                .ShouldBe((MediaFormat.Raster, "bmp"), culture);

            // The extension table, same character in the same role, and no content type at all so
            // the extension is the only thing that can decide it.
            MediaParts.Classify(null, "xl/media/IMAGE1.TIF")
                .ShouldBe((MediaFormat.Raster, "tiff"), culture);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Report_refuses_a_null_argument()
    {
        var report = new ReportBuilder(GuardedRun.Messages);

        Should.Throw<ArgumentNullException>(() => MediaParts.Report(null!, report));
        Should.Throw<ArgumentNullException>(() =>
            MediaParts.Report(Graph(Anchored("xl/media/image1.emf", "image/x-emf")), null!));
    }

    [Theory]
    [MemberData(nameof(ReportedArms))]
    public void An_anchored_picture_no_stage_decodes_is_unsupported(
        string partName,
        string contentType,
        string code,
        string featureId)
    {
        WorksheetRunResult result = Run(Anchored(partName, contentType));

        ReportWarning warning = result.Warning(code);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldContain(partName);
        warning.Location.ShouldNotBeNull().ObjectId.ShouldBe(partName);

        FeatureEntry entry = result.Feature(featureId, FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe(partName);
        entry.Detail.ShouldNotBeNullOrWhiteSpace();

        // §7's ladder: an unsupported occurrence is `unsupported-content`, exit 2.
        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }

    [Theory]
    [InlineData("xl/media/image1.png", "image/png")]
    [InlineData("xl/media/image1.jpeg", "image/jpeg")]
    public void A_pass_through_payload_is_not_this_stages_to_report(string partName, string contentType)
    {
        // §2.1's pass-through half: a JPEG or a PNG needs no codec, so neither codec arm may fire
        // and this stage says nothing about the payload. The picture is still reported — once per
        // anchored frame, by FS-03 §14.1's layer-7 picture arm, which draws it from the media table
        // (RE-1248) — at a stage this harness does not reach. Pinned as a silence for two reasons:
        // a sentence from this stage as well would be two about one picture (MediaParts' own
        // remarks draw that boundary), and widening F-IMG-transcode onto a pass-through payload is
        // the closure FS-01 OPEN-38 (b) rejected.
        WorksheetRunResult result = Run(Anchored(partName, contentType));

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Metafile);
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
        result.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("xl/media/image1.bmp", "image/bmp")]
    [InlineData("xl/media/image1.gif", "image/gif")]
    [InlineData("xl/media/image1.tif", "image/tiff")]
    [InlineData("xl/media/image1.tiff", null)]
    public void A_raster_is_the_images_modules_to_report_and_not_this_stages(string partName, string? contentType)
    {
        // FS-01 §2.1's transcode half (RE-1253). This stage used to report every raster as W4103 and
        // F-IMG-transcode `unsupported`, which was the honest sentence while no codec existed. The
        // images module now opens the part a stage later and owes it exactly one sentence of its own
        // — W4101 when it decodes, W4103 with the refusal when it does not — and this stage, which
        // reads no byte, cannot know which; a second sentence from here is what §2.1 forbids.
        // Rendlio.Images.Tests.MediaTranscodeTests is where the module's sentence is asserted.
        WorksheetRunResult result = Run(Anchored(partName, contentType));

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode);
        result.ExitCode.ShouldBe(0);

        // The classification under the silence did not move: the part is still a raster, which is
        // what hands it to the images module rather than to no one.
        MediaParts.Classify(contentType, partName).Format.ShouldBe(MediaFormat.Raster);
    }

    /// <summary>
    /// FS-01 §2.1.1: an SVG part is classified here and reported elsewhere — the sentence a reader
    /// is owed is about the picture that embeds it, which only layer 7 can write (RE-1254).
    /// </summary>
    /// <param name="partName">The SVG part.</param>
    /// <param name="contentType">What the package declares it to be, or nothing.</param>
    [Theory]
    [InlineData("xl/media/image2.svg", "image/svg+xml")]
    [InlineData("xl/media/image2.svg", null)]
    public void An_SVG_part_is_left_to_the_picture_that_embeds_it(string partName, string? contentType)
    {
        WorksheetRunResult result = Run(Anchored(partName, contentType));

        // Neither the old reading — W4103 + F-IMG-transcode, "an image nothing draws" — nor the
        // per-part W4104 the images module keeps for a part no anchored picture embeds: this stage
        // knows no frame, and says nothing.
        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Svg);
        result.ExitCode.ShouldBe(0);

        // And the part really is in the graph, drawing-sourced — otherwise the silence would be the
        // source filter's and the SVG arm untested.
        MediaParts.FromDrawings(Graph(Anchored(partName, contentType))).ShouldBe([partName]);
    }

    /// <summary>
    /// <see cref="MediaParts.FromDrawings"/> is the filter <see cref="MediaParts.Report"/> applies:
    /// drawing-sourced parts the container holds, each once however many drawings embed it.
    /// </summary>
    [Fact]
    public void The_drawing_sourced_parts_are_listed_once_each_and_nothing_else()
    {
        // A part two drawings embed is one entry.
        OpcPartGraph shared = Graph(TestPackage.Of(
            (
                "[Content_Types].xml",
                TestPackage.ContentTypes(
                    ("/xl/workbook.xml", TestPackage.WorkbookType),
                    ("/xl/media/shared.svg", "image/svg+xml"))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
            (
                "xl/worksheets/_rels/sheet1.xml.rels",
                TestPackage.Rels(
                    Rel.Office("rId1", "drawing", "../drawings/drawing1.xml"),
                    Rel.Office("rId2", "drawing", "../drawings/drawing2.xml"))),
            ("xl/drawings/drawing1.xml", "<wsDr/>"),
            ("xl/drawings/_rels/drawing1.xml.rels", TestPackage.Rels(Rel.Office("rId1", "image", "../media/shared.svg"))),
            ("xl/drawings/drawing2.xml", "<wsDr/>"),
            ("xl/drawings/_rels/drawing2.xml.rels", TestPackage.Rels(Rel.Office("rId1", "image", "../media/shared.svg"))),
            ("xl/media/shared.svg", NotAnImage)));

        MediaParts.FromDrawings(shared).ShouldBe(["xl/media/shared.svg"]);

        // A worksheet's background and a dangling target are not drawing-sourced parts the
        // container holds.
        MediaParts.FromDrawings(Graph(TestPackage.WithWorksheetBody(
                """<sheetData/><picture r:id="rIdBg"/>""",
                [Rel.Office("rIdBg", "image", "../media/background.svg")],
                ("xl/media/background.svg", NotAnImage))))
            .ShouldBeEmpty();
        MediaParts.FromDrawings(Graph(Anchored("xl/media/image1.svg", "image/svg+xml", withMedia: false)))
            .ShouldBeEmpty();

        Should.Throw<ArgumentNullException>(() => MediaParts.FromDrawings(null!));
    }

    [Fact]
    public void A_worksheet_sourced_image_is_left_to_FS_03()
    {
        // The sheet background: §3 reads `picture` as a flag and never resolves its `@r:id`, and
        // FS-03 §10 reports it as W3015 + F-LAY-background `skipped` because Excel never prints one
        // at any milestone. A second sentence here would double-report one picture and take a
        // background-only workbook to exit 2, which §10 explicitly does not want. Driven with a
        // metafile rather than a PNG or a raster, so the silence is the source filter's doing and
        // not an arm's: this stage reports a metafile a drawing reaches, and says nothing about a
        // pass-through payload or a raster whatever reaches it.
        WorksheetRunResult result = Run(TestPackage.WithWorksheetBody(
            """<sheetData/><picture r:id="rIdBg"/>""",
            [Rel.Office("rIdBg", "image", "../media/background.emf")],
            ("xl/media/background.emf", NotAnImage)));

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Metafile);
        result.ExitCode.ShouldBe(0);

        // And the part really is in the graph — otherwise this test would pass for the wrong
        // reason, and the source filter would be untested.
        Graph(TestPackage.WithWorksheetBody(
                """<sheetData/><picture r:id="rIdBg"/>""",
                [Rel.Office("rIdBg", "image", "../media/background.emf")],
                ("xl/media/background.emf", NotAnImage)))
            .OfRole(PartRole.Image)
            .Select(static part => part.Target)
            .ShouldBe(["xl/media/background.emf"]);
    }

    [Fact]
    public void A_chart_sourced_image_is_left_to_FS_05()
    {
        // The second arm of the source filter, and the one a reader would assume is theoretical: a
        // chart's picture fill. It is not theoretical. PartRole.Chart is never
        // PartReadMode.Detected — fully parsed when the ECMA chart type conferred the role,
        // streamed when the Microsoft chartEx type did — and OpcPartGraph.Walk skips only
        // Detected and Unknown, so a chart part's own .rels ARE read and its media does arrive
        // as a PartRole.Image node whose Source is the chart.
        //
        // FS-05 owns everything reached from a chart part, so reporting it here would put two
        // sentences about one object in the report — F-IMG-transcode beside the F-CHT-* entries
        // FS-05 §12 raises for the same chart — and take a chart-only workbook to exit 2 by way of
        // the images module. Exactly the double-report
        // A_worksheet_sourced_image_is_left_to_FS_03 exists to prevent, one module over.
        //
        // This is now half of a pair. §12 landed the other half: the chart the fill belongs to IS
        // reported (W4021 + a features[] entry per construct), so the boundary is a hand-off rather
        // than a silence, and Rendlio.Charts.Tests.ChartFixtureTests
        // .The_chart_sourced_picture_fill_is_left_to_FS_05_and_FS_05_speaks_for_it asserts both
        // sides over a committed package. What stays here is the FS-01 side: this front says
        // nothing.
        //
        // Declared image/x-emf, which this stage reports when a drawing reaches it — so a silence
        // here is the filter's doing and not the pass-through or the raster arm's, both of which are
        // silent at this stage whatever the source.
        byte[] container = TestPackage.WithAnchoredMedia(
            "xl/media/chartfill.emf",
            "image/x-emf",
            anchor: TestPackage.MediaAnchor.Chart);

        WorksheetRunResult result = Run(container);

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Metafile);
        result.ExitCode.ShouldBe(0);

        // The non-vacuity leg, and the half that makes the silence mean something: the media part
        // really reaches the graph, and it really arrives sourced from the chart rather than from
        // the drawing. Without this the test would pass just as well against a package whose chart
        // relationship resolved to nothing.
        GraphPart image = Graph(container).OfRole(PartRole.Image).ShouldHaveSingleItem();

        image.Target.ShouldBe("xl/media/chartfill.emf");
        image.Source.ShouldBe("xl/charts/chart1.xml");
        image.ReadMode.ShouldBe(PartReadMode.Recorded);

        // The chart part it came through, whose mode moved with FS-05 §12 and moved again with
        // §1-§2's model read. Asserted here because this test's whole premise is that the walk
        // follows a chart part's relationships, and the mode is the thing a future edit would
        // change without meaning to.
        Graph(container).OfRole(PartRole.Chart).ShouldHaveSingleItem().ReadMode
            .ShouldBe(PartReadMode.FullyParsed);
    }

    [Fact]
    public void One_media_part_two_drawings_embed_is_one_picture()
    {
        // Keyed by part name, not by relationship: two drawings sharing a logo is one picture
        // missing from the output, and a count of two would overstate the damage. The same reason
        // DetectOnlyParts keys its own guard by target.
        WorksheetRunResult result = Run(TestPackage.Of(
            (
                "[Content_Types].xml",
                TestPackage.ContentTypes(
                    ("/xl/workbook.xml", TestPackage.WorkbookType),
                    ("/xl/media/shared.emf", "image/x-emf"))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", TestPackage.Workbook()),
            (
                "xl/_rels/workbook.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"))),
            ("xl/worksheets/sheet1.xml", TestPackage.Worksheet()),
            (
                "xl/worksheets/_rels/sheet1.xml.rels",
                TestPackage.Rels(
                    Rel.Office("rId1", "drawing", "../drawings/drawing1.xml"),
                    Rel.Office("rId2", "drawing", "../drawings/drawing2.xml"))),
            ("xl/drawings/drawing1.xml", "<wsDr/>"),
            (
                "xl/drawings/_rels/drawing1.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "image", "../media/shared.emf"))),
            ("xl/drawings/drawing2.xml", "<wsDr/>"),
            (
                "xl/drawings/_rels/drawing2.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "image", "../media/shared.emf"))),
            ("xl/media/shared.emf", NotAnImage)));

        result.Count(ParseWarnings.MetafileNotRendered).ShouldBe(1);
        result.Feature(Features.F_IMG_Metafile, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    /// <summary>What hangs on the sheet beside its legacy drawing, and how many metafiles are named.</summary>
    [Theory]
    [InlineData("oleObject", 1)]
    [InlineData("control", 1)]
    [InlineData("package", 1)]
    [InlineData("comments", 0)]
    public void The_metafile_an_embedded_object_shows_itself_by_is_named(string neighbour, int named)
    {
        // Excel prints it, and nothing of it is on our page. Without an object on the sheet the same
        // picture is the background of a note or stands in a header, which have entries of their own.
        WorksheetRunResult result = Run(WithLegacyDrawing(neighbour, "xl/media/image1.emf"));

        result.Count(ParseWarnings.MetafileNotRendered).ShouldBe(named);
        FeatureEntry[] entries = [.. result.Features.Where(static entry => entry.Id == Features.F_IMG_Metafile)];
        entries.Sum(static entry => entry.Count).ShouldBe(named);
        entries.ShouldAllBe(static entry => entry.Status == FeatureStatus.Unsupported
            && entry.Locations.Single().ObjectId == "xl/media/image1.emf");
    }

    [Fact]
    public void A_raster_an_embedded_object_shows_itself_by_is_not_called_a_metafile()
    {
        // The object's own entry says that it is not drawn.
        WorksheetRunResult result = Run(WithLegacyDrawing("oleObject", "xl/media/image1.png"));

        result.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Metafile || entry.Id == Features.F_IMG_Transcode);
        result.Feature(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Fact]
    public void A_metafile_that_is_a_picture_and_an_objects_too_is_named_once()
    {
        WorksheetRunResult result = Run(WithLegacyDrawing(
            "oleObject",
            "xl/media/image1.emf",
            [Rel.Office("rId3", "drawing", "../drawings/drawing1.xml")],
            ("xl/drawings/drawing1.xml", "<wsDr/>"),
            (
                "xl/drawings/_rels/drawing1.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "image", "../media/image1.emf")))));

        result.Count(ParseWarnings.MetafileNotRendered).ShouldBe(1);
        result.Feature(Features.F_IMG_Metafile, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("<Relationships><Relationship></Relationships>", 1)]
    [InlineData("", 1)]
    [InlineData("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"/>""", 0)]
    public void A_legacy_drawing_whose_relationships_do_not_read_costs_a_warning_and_no_page(string rels, int warned)
    {
        // The list is read for the metafiles alone, so a broken one loses those entries and never the
        // conversion, nor the entry of the object itself.
        WorksheetRunResult result = Run(TestPackage.WithWorksheetBody(
            """<sheetData/><legacyDrawing r:id="rId1"/>""",
            [
                Rel.Office("rId1", "vmlDrawing", "../drawings/vmlDrawing1.vml"),
                Rel.Office("rId2", "oleObject", "../embeddings/oleObject1.bin"),
            ],
            ("xl/drawings/vmlDrawing1.vml", "<xml/>"),
            ("xl/drawings/_rels/vmlDrawing1.vml.rels", rels),
            ("xl/embeddings/oleObject1.bin", NotAnImage)));

        result.Count(ParseWarnings.MalformedOptionalPart).ShouldBe(warned);
        result.Count(ParseWarnings.MetafileNotRendered).ShouldBe(0);
        result.Feature(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Fact]
    public void A_relationship_pointing_at_nothing_reports_no_picture()
    {
        // A dangling `r:embed` does not make Excel refuse the file and does not make the parse warn
        // (IMG/raster-transcode's README records the measurement). There are no bytes and no format
        // to name, so this stage says nothing: an unreachable picture is the drawing's story, and
        // §2's walk has already recorded the arrow.
        WorksheetRunResult result = Run(Anchored("xl/media/image1.emf", "image/x-emf", withMedia: false));

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Metafile);
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Reporting_twice_over_one_graph_would_double_the_entries()
    {
        // The idempotence contract stated the way DetectOnlyPartsTests states its own: per part
        // within one call, not per call. Asserted so the pipeline's "called once, immediately after
        // the graph" is a requirement on the caller rather than a hope.
        var builder = new ReportBuilder(GuardedRun.Messages);
        OpcPartGraph graph = Graph(Anchored("xl/media/image1.emf", "image/x-emf"));

        MediaParts.Report(graph, builder);
        MediaParts.Report(graph, builder);

        CompatibilityReport report = GraphRun.Seal(builder);
        report.Warnings.Count(static warning =>
            string.Equals(warning.Code, ParseWarnings.MetafileNotRendered, StringComparison.Ordinal))
            .ShouldBe(2);
    }

    private static byte[] Anchored(string partName, string? contentType, bool withMedia = true) =>
        TestPackage.WithAnchoredMedia(partName, contentType, withMedia);

    /// <summary>A sheet with a legacy drawing that has a picture, and one other part beside it.</summary>
    private static byte[] WithLegacyDrawing(
        string neighbour,
        string media,
        IEnumerable<Rel>? more = null,
        params (string Name, string Content)[] extra) =>
        TestPackage.WithWorksheetBody(
            """<sheetData/><legacyDrawing r:id="rId1"/>""",
            [
                Rel.Office("rId1", "vmlDrawing", "../drawings/vmlDrawing1.vml"),
                Rel.Office("rId2", neighbour, "../neighbour1.bin"),
                .. more ?? [],
            ],
            [
                ("xl/drawings/vmlDrawing1.vml", "<xml/>"),
                (
                    "xl/drawings/_rels/vmlDrawing1.vml.rels",
                    TestPackage.Rels(Rel.Office("rId1", "image", "../media/" + Path.GetFileName(media)))),
                (media, NotAnImage),
                ("xl/neighbour1.bin", NotAnImage),
                .. extra,
            ]);

    private static WorksheetRunResult Run(byte[] container) => WorksheetRun.Build(container);

    private static OpcPartGraph Graph(byte[] container) =>
        GraphRun.Build(container).Graph.ShouldNotBeNull();
}
