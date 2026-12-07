using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §2.1's M1 media-detection table: which arm a media part falls in, what that arm reports,
/// and the two boundaries the stage deliberately does not cross.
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

        // Neither resolves. The token is the declared type — the fact the file actually stated —
        // then the extension, then the placeholder. §2.1's last row, FS-01 OPEN-38 (b) and the
        // webp/undeclared half of (a).
        //
        // SVG is no longer one of OPEN-38's questions — §2.1 gives it its own row (W4104,
        // F-IMG-svg) and §2.1.1 the rule — but that row is declared and not yet raised: the arm
        // lands with the reader and the fixtures in RE-1254, and until then an SVG part is
        // Unrecognised like any other unnamed format. This row is the "until then", and the change
        // that adds the arm is expected to move it.
        { "image/svg+xml", "xl/media/image1.svg", MediaFormat.Unrecognised, "image/svg+xml" },
        { null, "xl/media/image1.webp", MediaFormat.Unrecognised, "webp" },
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
            "xl/media/image1.bmp", "image/bmp",
            ParseWarnings.MediaNotRendered, Features.F_IMG_Transcode
        },
        {
            "xl/media/image1.emf", "image/x-emf",
            ParseWarnings.MetafileNotRendered, Features.F_IMG_Metafile
        },
        {
            // OPEN-38's documented fallback: reported under the raster arm rather than left
            // silent, because §2.1 words that arm as "any other raster format".
            "xl/media/image1.webp", "image/webp",
            ParseWarnings.MediaNotRendered, Features.F_IMG_Transcode
        },
        {
            // An SVG part, which FS-01 §2.1 now gives a row of its own — W4104 + F-IMG-svg,
            // §2.1.1 — and which this stage does not raise yet: RE-1254 lands the arm together
            // with the svgBlip reader and the fixtures that can assert against it. Pinned at the
            // value the engine actually produces, so the arm's absence is a stated interim rather
            // than a silence, and so the change that adds it has a row to move.
            "xl/media/logo.svg", "image/svg+xml",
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
            MediaParts.Report(Graph(Anchored("xl/media/image1.bmp", "image/bmp")), null!));
    }

    [Theory]
    [MemberData(nameof(ReportedArms))]
    public void An_anchored_picture_the_codec_has_not_normalised_is_unsupported(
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
    public void A_pass_through_payload_is_reported_by_nothing_yet(string partName, string contentType)
    {
        // §2.1's pass-through half. Nothing draws a picture at this milestone, so a PNG is missing
        // from the output as surely as a BMP is — and nothing says so, which is the residual half
        // of FS-01 OPEN-38 (b) rather than a decision this stage made. Pinned as a silence so that
        // closing the gap has to change this test on purpose, the way the IMG fixtures' own silence
        // assertions did.
        //
        // Since RE-784 the silence is narrower than it was, and the third assertion is what says
        // which half moved: the *id* exists — F_IMG_Picture, OPEN-38 (b)'s registry half, minted on
        // this module's row — and the *occurrence* does not. RE-1157 lands that occurrence together
        // with the fixture OPEN-38 (b) asks for, and it is this line it has to come through.
        WorksheetRunResult result = Run(Anchored(partName, contentType));

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Metafile);
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Picture);
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void A_worksheet_sourced_image_is_left_to_FS_03()
    {
        // The sheet background: §3 reads `picture` as a flag and never resolves its `@r:id`, and
        // FS-03 §10 reports it as W3015 + F-LAY-background `skipped` because Excel never prints one
        // at any milestone. A second sentence here would double-report one picture and take a
        // background-only workbook to exit 2, which §10 explicitly does not want. Driven with a BMP
        // rather than a PNG, so the silence is the source filter's doing and not the pass-through
        // arm's.
        WorksheetRunResult result = Run(TestPackage.WithWorksheetBody(
            """<sheetData/><picture r:id="rIdBg"/>""",
            [Rel.Office("rIdBg", "image", "../media/background.bmp")],
            ("xl/media/background.bmp", NotAnImage)));

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode);
        result.ExitCode.ShouldBe(0);

        // And the part really is in the graph — otherwise this test would pass for the wrong
        // reason, and the source filter would be untested.
        Graph(TestPackage.WithWorksheetBody(
                """<sheetData/><picture r:id="rIdBg"/>""",
                [Rel.Office("rIdBg", "image", "../media/background.bmp")],
                ("xl/media/background.bmp", NotAnImage)))
            .OfRole(PartRole.Image)
            .Select(static part => part.Target)
            .ShouldBe(["xl/media/background.bmp"]);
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
        // Declared image/bmp, so a silence here is the filter's doing and not the pass-through arm's.
        byte[] container = TestPackage.WithAnchoredMedia(
            "xl/media/chartfill.bmp",
            "image/bmp",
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

        image.Target.ShouldBe("xl/media/chartfill.bmp");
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
                    ("/xl/media/shared.bmp", "image/bmp"))),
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
                TestPackage.Rels(Rel.Office("rId1", "image", "../media/shared.bmp"))),
            ("xl/drawings/drawing2.xml", "<wsDr/>"),
            (
                "xl/drawings/_rels/drawing2.xml.rels",
                TestPackage.Rels(Rel.Office("rId1", "image", "../media/shared.bmp"))),
            ("xl/media/shared.bmp", NotAnImage)));

        result.Count(ParseWarnings.MediaNotRendered).ShouldBe(1);
        result.Feature(Features.F_IMG_Transcode, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Fact]
    public void A_relationship_pointing_at_nothing_reports_no_picture()
    {
        // A dangling `r:embed` does not make Excel refuse the file and does not make the parse warn
        // (IMG/raster-transcode's README records the measurement). There are no bytes and no format
        // to name, so this stage says nothing: an unreachable picture is the drawing's story, and
        // §2's walk has already recorded the arrow.
        WorksheetRunResult result = Run(Anchored("xl/media/image1.bmp", "image/bmp", withMedia: false));

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode);
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Reporting_twice_over_one_graph_would_double_the_entries()
    {
        // The idempotence contract stated the way DetectOnlyPartsTests states its own: per part
        // within one call, not per call. Asserted so the pipeline's "called once, immediately after
        // the graph" is a requirement on the caller rather than a hope.
        var builder = new ReportBuilder(GuardedRun.Messages);
        OpcPartGraph graph = Graph(Anchored("xl/media/image1.bmp", "image/bmp"));

        MediaParts.Report(graph, builder);
        MediaParts.Report(graph, builder);

        CompatibilityReport report = GraphRun.Seal(builder);
        report.Warnings.Count(static warning =>
            string.Equals(warning.Code, ParseWarnings.MediaNotRendered, StringComparison.Ordinal))
            .ShouldBe(2);
    }

    private static byte[] Anchored(string partName, string? contentType, bool withMedia = true) =>
        TestPackage.WithAnchoredMedia(partName, contentType, withMedia);

    private static WorksheetRunResult Run(byte[] container) => WorksheetRun.Build(container);

    private static OpcPartGraph Graph(byte[] container) =>
        GraphRun.Build(container).Graph.ShouldNotBeNull();
}
