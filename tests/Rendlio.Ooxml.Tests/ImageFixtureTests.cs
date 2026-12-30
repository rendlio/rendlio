using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The two committed fixtures for FS-01 §2.1's image codec normalisation:
/// <c>IMG/raster-transcode</c> (the three formats that transcode to PNG, W4101,
/// <c>F-IMG-transcode</c>) and <c>IMG/vector-metafile</c> (the two that never render, W4102,
/// <c>F-IMG-metafile</c>).
/// </summary>
/// <remarks>
/// <para><b>These fixtures were written before their implementation</b>, which CONTRIBUTING.md's hard
/// rules require and <c>FEATURE-REGISTRY-TOOLING.md</c> §6.3 dates: both feature rows were due a
/// fixture at gate G1 because M1S and OUT content must be flagged honestly from G1. For several
/// milestones the honest-flagging half was asserted as a *silence*, then as §2.1's M1 detection —
/// one W4103 and one <c>unsupported</c> occurrence per raster — each pinned so that the next step
/// had to change these tests on purpose. RE-1253 was that step for the rasters: the images module
/// transcodes all three, so the raster package's report is W4101 three times and
/// <c>F-IMG-transcode</c> <c>rendered</c> three times at exit 0, written by a stage this project's
/// harness does not reach — <c>Rendlio.Images.Tests.MediaTranscodeTests</c>,
/// <c>Rendlio.Cli.Tests.CliImageFlaggingTests</c> and
/// <c>Rendlio.Engine.Tests.RasterTranscodeConversionTests</c> read it. What this file holds of the
/// raster package is the graph stage's half of that division: it says nothing about a raster. The
/// metafile package is unchanged — W4102 and <c>unsupported</c> per part, exit 2 — because that row
/// is OUT.</para>
/// <para>Nothing here asserts a pixel. What the fixtures owe a decoder is five parts it can be
/// handed, and the magic-byte assertions below are how the committed bytes are held to that
/// independently of the generator.</para>
/// </remarks>
public sealed class ImageFixtureTests
{
    public static TheoryData<string> AllFixtures
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string fixture in ImageFixtures.All)
            {
                data.Add(fixture);
            }

            return data;
        }
    }

    /// <summary>
    /// The fixtures whose media parts fall in an arm of §2.1's media table that <em>this stage</em>
    /// reports — the ones <see cref="Arm"/> can answer for. Since RE-1253 that is the metafile
    /// package alone.
    /// </summary>
    /// <remarks>
    /// <see cref="ImageFixtures.RasterTranscode"/> left this list with RE-1253: its three rasters
    /// are the images module's to transcode and to report, and the graph stage's silence about them
    /// is asserted on its own below. <see cref="ImageFixtures.AnchoredPicture"/> was never here and
    /// must not be: its payloads are pass-through, so §2.1's table gives them no warning and no
    /// codec row at all. What it earns instead — <c>F-IMG-picture</c>, one occurrence per anchored
    /// frame — is recorded by layer 7's picture arm (FS-03 §14.1, RE-1248), which this project's
    /// run harness does not reach. That boundary is asserted below rather than skipped over, and end
    /// to end by <c>Rendlio.Engine.Tests.DrawingFlaggingFixtureTests</c>.
    /// </remarks>
    public static TheoryData<string> CodecFixtures => [ImageFixtures.VectorMetafile];

    /// <summary>Fixture, media part, and the bytes that part must start with.</summary>
    public static TheoryData<string, string, byte[]> MediaSignatures => new()
    {
        // PNG's eight-byte signature, and the JPEG SOI + the first marker after it. The pass-through
        // pair FS-01 OPEN-38 (b) asks for: neither needs a codec, which is the whole reason §2.1's
        // table said `none` about them for as long as it did.
        { ImageFixtures.AnchoredPicture, "xl/media/image1.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A] },
        { ImageFixtures.AnchoredPicture, "xl/media/image2.jpg", [0xFF, 0xD8, 0xFF, 0xDB] },

        // BITMAPFILEHEADER's bfType, "BM".
        { ImageFixtures.RasterTranscode, "xl/media/image1.bmp", [0x42, 0x4D] },

        // The GIF89a version block; GIF87a would be the other legal spelling.
        { ImageFixtures.RasterTranscode, "xl/media/image2.gif", [0x47, 0x49, 0x46, 0x38, 0x39, 0x61] },

        // TIFF's little-endian byte order plus the 42 that fixes it ("II", 0x002A).
        { ImageFixtures.RasterTranscode, "xl/media/image3.tif", [0x49, 0x49, 0x2A, 0x00] },

        // EMR_HEADER: iType 1, nSize 88. The " EMF" signature at offset 40 is asserted separately
        // below, because a leading record type is not on its own an EMF.
        { ImageFixtures.VectorMetafile, "xl/media/image1.emf", [0x01, 0x00, 0x00, 0x00, 0x58, 0x00, 0x00, 0x00] },

        // The Aldus placeable-metafile key, 0xD7CDC69A little-endian.
        { ImageFixtures.VectorMetafile, "xl/media/image2.wmf", [0xD7, 0xCD, 0xC6, 0x9A] },
    };

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void The_committed_fixture_still_matches_its_generator(string fixture)
    {
        // The tests read the committed bytes, not freshly generated ones — a self-updating oracle
        // proves nothing. This is what keeps the two from drifting apart silently.
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(ImageFixtures.Build(fixture), fixture);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void Every_generator_reproduces_the_committed_bytes_under_any_current_culture(string culture)
    {
        // The same reason ParseFixtureTests gives: the test above only ever runs invariant, so a
        // culture-sensitive format inside a generator reaches `main` green and then reds on the
        // first machine that regenerates a fixture under another locale.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            foreach (string fixture in ImageFixtures.All)
            {
                File.ReadAllBytes(RepoPaths.FixtureInput(fixture))
                    .ShouldBe(ImageFixtures.Build(fixture), $"{fixture} under {culture}");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_fixture_stays_under_the_size_limit(string fixture)
    {
        // CONTRIBUTING.md: fixtures are under 200 KB. These are a few kilobytes — every image in them is
        // a hand-written header, so the ceiling is nowhere near.
        new FileInfo(RepoPaths.FixtureInput(fixture)).Length.ShouldBeLessThan(200 * 1024, fixture);
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void The_sheet_reaches_its_drawing_and_the_drawing_its_media(string fixture)
    {
        // FS-01 §2.1 lists both the `drawing` and the `image` relationship types, so the walk
        // follows the sheet to the drawing and the drawing to the media. The drawing is Streamed —
        // DrawingReader takes FS-03 §14's anchors out of it — and the media are still Recorded:
        // their bytes are exposed by id and opened by the images module a stage later (a raster is
        // decoded there since RE-1253), not here.
        OpcPartGraph graph = Graph(fixture).Graph.ShouldNotBeNull();

        GraphPart drawing = graph.OfRole(PartRole.Drawing).ToList().ShouldHaveSingleItem();
        drawing.Target.ShouldBe(ImageFixtures.DrawingPart);
        drawing.ReadMode.ShouldBe(PartReadMode.Streamed);
        drawing.Source.ShouldBe(ImageFixtures.WorksheetPart);
        drawing.Part.ShouldNotBeNull();

        IReadOnlyList<MediaSpec> media = ImageFixtures.Media(fixture);
        List<GraphPart> images = [.. graph.OfRole(PartRole.Image)];

        images.Select(static part => part.Target).ShouldBe(media.Select(static spec => spec.PartName));
        images.ShouldAllBe(part => part.ReadMode == PartReadMode.Recorded);
        images.ShouldAllBe(part => part.Source == ImageFixtures.DrawingPart);

        // Reached through the drawing's own relationship ids, not by name: §2 says the
        // conventional part names are illustrative and a producer may put any role anywhere.
        for (int index = 0; index < media.Count; index++)
        {
            graph.Related(ImageFixtures.DrawingPart, ImageFixtures.EmbedId(index))
                .ShouldNotBeNull()
                .Target
                .ShouldBe(media[index].PartName);
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_media_part_declares_the_content_type_its_extension_promises(string fixture)
    {
        // The extension is what a codec sniffer has before it opens a byte, and
        // [Content_Types].xml is where the package commits to it. A Default per extension rather
        // than an Override per part, which is how Excel writes media.
        ContentTypeMap contentTypes = Graph(fixture).Graph.ShouldNotBeNull().ContentTypes;

        foreach (MediaSpec spec in ImageFixtures.Media(fixture))
        {
            contentTypes.For(spec.PartName).ShouldBe(spec.ContentType, spec.PartName);
        }

        contentTypes.For(ImageFixtures.DrawingPart).ShouldBe(ImageFixtures.DrawingContentType);
    }

    [Theory]
    [MemberData(nameof(CodecFixtures))]
    public void Every_media_part_is_flagged_and_the_run_exits_two(string fixture)
    {
        // §2.1's media table: one warning and one `unsupported` occurrence per media part, which
        // FS-01 §7's ladder resolves to `unsupported-content` and exit 2. The count is the number of
        // media parts, not one per package — two metafiles are two pictures missing from the output,
        // and a report that said "an image" would understate it.
        WorksheetRunResult result = Run(fixture);
        int media = ImageFixtures.Media(fixture).Count;

        result.ExitCode.ShouldBe(2);
        result.Status.ShouldBe(ReportStatus.UnsupportedContent);

        (string code, string featureId) = Arm(fixture);
        result.Count(code).ShouldBe(media);
        result.Warnings.ShouldAllBe(warning => warning.Severity == WarningSeverity.Warn);

        FeatureEntry entry = result.Feature(featureId, FeatureStatus.Unsupported);
        entry.Count.ShouldBe(media);
        entry.Locations.Select(static location => location.ObjectId)
            .ShouldBe(ImageFixtures.Media(fixture).Select(static spec => spec.PartName));
        entry.Detail.ShouldNotBeNullOrWhiteSpace();

        // And no `rendered` claim beside the honest one: a second entry saying so would put both
        // readings in one report with no way to tell which occurrence each covered.
        result.HasFeature(featureId, FeatureStatus.Rendered).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(CodecFixtures))]
    public void The_codec_warning_names_each_part_and_the_format_the_package_declared(string fixture)
    {
        // Both templates carry {name} and {codec}, so every part is a distinct sentence — the
        // reason MediaParts collapses nothing, unlike DetectOnlyParts' placeholder-free codes. The
        // codec token is read off [Content_Types].xml rather than off the bytes: §1.2 rule 3, and
        // the reason a hostile metafile never reaches a decoder through this stage.
        string code = Arm(fixture).Code;

        IReadOnlyList<string> messages =
        [
            .. Run(fixture).Warnings
                .Where(warning => string.Equals(warning.Code, code, StringComparison.Ordinal))
                .Select(static warning => warning.Message),
        ];

        foreach (MediaSpec spec in ImageFixtures.Media(fixture))
        {
            (MediaFormat _, string codec) = MediaParts.Classify(spec.ContentType, spec.PartName);

            messages.ShouldContain(
                message => message.Contains(spec.PartName, StringComparison.Ordinal)
                    && message.Contains("(" + codec + ")", StringComparison.Ordinal),
                $"{spec.PartName} ({codec})");
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void The_graph_stage_never_raises_W4101(string fixture)
    {
        // W4101's sentence is "Image '{name}' transcoded ({codec} → png)", which is a claim about
        // work that was done — and the work is the images module's (RE-1253), a stage after this
        // one. This stage opens no media part, so it may never say it, over any fixture; the raster
        // package's three W4101 are asserted where they are raised
        // (Rendlio.Images.Tests.MediaTranscodeTests).
        Run(fixture).Has(ParseWarnings.ImageTranscoded).ShouldBeFalse();
    }

    [Fact]
    public void The_raster_package_is_left_to_the_images_module_and_this_stage_says_nothing()
    {
        // README assertions 4 and 5 from this stage's side. Until RE-1253 the M1 media-detection
        // table reported each of the three rasters here — W4103 and F-IMG-transcode `unsupported`,
        // exit 2 — because no codec existed. The images module now transcodes them, and its W4101
        // is the one sentence each part earns; a W4103 from here as well would be two sentences
        // about one picture, which FS-01 §2.1 forbids, and a false one.
        WorksheetRunResult result = Run(ImageFixtures.RasterTranscode);

        result.Warnings.ShouldBeEmpty();
        result.Features.ShouldNotContain(static entry => entry.Id == Features.F_IMG_Transcode);
        result.ExitCode.ShouldBe(0);

        // And the three parts really are rasters to this stage — classified, and handed on.
        ImageFixtures.Media(ImageFixtures.RasterTranscode)
            .Select(static spec => MediaParts.Classify(spec.ContentType, spec.PartName).Format)
            .ShouldAllBe(static format => format == MediaFormat.Raster);
    }

    [Theory]
    [MemberData(nameof(CodecFixtures))]
    public void The_parse_itself_still_warns_about_nothing(string fixture)
    {
        // Every relationship type in these packages is one §2.1 lists, so there is no W1009 the way
        // PARSE/workbook-sheets has three, and no §2.2 detect-only part either. Kept as its own
        // assertion after the media stage landed: the codes above are the *only* thing these
        // packages say, and a stray W1xxx hiding behind a now-non-empty warning list is exactly
        // what the original "reports nothing at all" test was protecting.
        Run(fixture).Warnings
            .Select(static warning => warning.Code)
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([Arm(fixture).Code]);
    }

    [Fact]
    public void The_pass_through_pair_says_nothing_at_this_stage_and_that_is_the_boundary()
    {
        // FS-01 §2.1's last row is the one entry in that table this stage does NOT record. A JPEG
        // and a PNG need no codec, so neither codec arm may fire for them; what they earn is
        // F-IMG-picture, one occurrence per anchored FRAME, written by layer 7's picture arm when it
        // draws (or declines) the frame — a stage this project's harness does not reach.
        //
        // Asserted here rather than left implicit, because the silence is load-bearing in two
        // directions. A change that closed OPEN-38 (b) by widening F-IMG-transcode onto
        // pass-through payloads would light up this run and is refused here; and a change that
        // ALSO emitted the picture entry from MediaParts would put two sentences about one picture
        // in the report — the boundary MediaParts' own remarks draw for the background and
        // chart-sourced arms — and is refused here too. What the package does say is asserted end
        // to end by Rendlio.Engine.Tests.DrawingFlaggingFixtureTests.
        WorksheetRunResult result = Run(ImageFixtures.AnchoredPicture);

        result.Warnings.ShouldBeEmpty();
        result.HasFeature(Features.F_IMG_Transcode, FeatureStatus.Unsupported).ShouldBeFalse();
        result.HasFeature(Features.F_IMG_Metafile, FeatureStatus.Unsupported).ShouldBeFalse();
        result.HasFeature(Features.F_IMG_Picture, FeatureStatus.Unsupported).ShouldBeFalse();
        result.ExitCode.ShouldBe(0);
    }

    /// <summary>Which §2.1 arm a fixture's media parts fall in: the code, and the id they report.</summary>
    /// <remarks>
    /// Total over <see cref="CodecFixtures"/> and deliberately not over
    /// <see cref="ImageFixtures.All"/>: <see cref="ImageFixtures.AnchoredPicture"/> falls in no
    /// codec arm, and <see cref="ImageFixtures.RasterTranscode"/>'s is the images module's since
    /// RE-1253 — a silent default here would have let either answer with some other fixture's.
    /// </remarks>
    private static (string Code, string FeatureId) Arm(string fixture) => fixture switch
    {
        ImageFixtures.VectorMetafile => (ParseWarnings.MetafileNotRendered, Features.F_IMG_Metafile),
        _ => throw new ArgumentOutOfRangeException(
            nameof(fixture),
            fixture,
            "An IMG fixture with no §2.1 arm: add one rather than letting the theory skip it."),
    };

    [Theory]
    [MemberData(nameof(MediaSignatures))]
    public void Every_committed_media_part_starts_with_its_format_signature(
        string fixture,
        string partName,
        byte[] signature)
    {
        // Read out of the committed ZIP rather than from the generator: this is the assertion that
        // says the bytes on disk are still five distinct image formats, and it holds even if
        // somebody rewrites the generator to produce something else.
        Media(fixture, partName).Take(signature.Length).ShouldBe(signature, partName);
    }

    [Fact]
    public void The_EMF_carries_the_signature_that_makes_it_an_EMF()
    {
        // ENHMETAHEADER.dSignature at offset 40, ENHMETA_SIGNATURE = 0x464D4520, which spells
        // " EMF" little-endian. A record type of 1 alone would not distinguish the format.
        Media(ImageFixtures.VectorMetafile, "xl/media/image1.emf")
            .Skip(40)
            .Take(4)
            .ShouldBe([0x20, 0x45, 0x4D, 0x46]);
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void The_drawing_anchors_one_picture_per_media_part(string fixture)
    {
        // The drawing is what makes the media *reachable* — an unreferenced part is a part FS-12
        // §3.1 never inflates ("'On demand' means reachable"), and a media part no drawing embeds
        // would be a fixture that pins nothing. Counted from the committed markup, one
        // `oneCellAnchor` and one `r:embed` per part.
        string drawing = Part(fixture, ImageFixtures.DrawingPart);
        IReadOnlyList<MediaSpec> media = ImageFixtures.Media(fixture);

        Occurrences(drawing, "<xdr:oneCellAnchor>").ShouldBe(media.Count);

        for (int index = 0; index < media.Count; index++)
        {
            Occurrences(drawing, $"r:embed=\"{ImageFixtures.EmbedId(index)}\"").ShouldBe(1);
            Occurrences(drawing, $"name=\"{media[index].PictureName}\"").ShouldBe(1);
        }
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void The_worksheet_states_one_sheetView_and_a_sheetData(string fixture)
    {
        // RE-141: an empty `sheetViews` and a missing `sheetData` are each on their own enough for
        // desktop Excel to refuse the package, and both fixtures here are declared `opens` in
        // spec/excel-verdicts.json. ParseFixtureTests makes the same check over the PARSE tree;
        // these worksheets come from a different generator, so they need their own.
        string worksheet = Part(fixture, ImageFixtures.WorksheetPart);

        worksheet.ShouldNotContain("<sheetViews/>");
        worksheet.ShouldContain("<sheetView ");
        worksheet.ShouldContain("<sheetData/>");
        worksheet.ShouldContain($"""<drawing r:id="{ImageFixtures.DrawingRelationshipId}"/>""");
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void Every_anchor_states_the_extent_the_ledger_row_was_measured_at(string fixture)
    {
        // The other half of the `opens` row, and the half nothing pinned. Both READMEs cite the
        // same Excel observation — "msoPicture shapes at 72 pt × 72 pt, which is the anchor
        // extent" — and 914 400 EMU is one inch, so 72 pt is that number and no other. A generator
        // edit that moved the extent would leave two ledger rows quoting a measurement the bytes no
        // longer produce, which is the exact rot ExcelVerdictFixturePackageTests exists to catch;
        // asserted from the committed markup so it reds here first.
        const int emuPerPoint = 12_700;
        (ImageFixtures.AnchorExtentEmu / emuPerPoint).ShouldBe(72);

        string drawing = Part(fixture, ImageFixtures.DrawingPart);
        int pictures = ImageFixtures.Media(fixture).Count;

        // Twice per picture: `xdr:ext` is what oneCellAnchor states outright and `a:ext` is the
        // shape's own transform. Both, because a picture whose two disagree is a shape Excel
        // resolves by one of them and a layout stage by the other.
        Occurrences(drawing, $"""<xdr:ext cx="{ImageFixtures.AnchorExtentEmu}" cy="{ImageFixtures.AnchorExtentEmu}"/>""")
            .ShouldBe(pictures);
        Occurrences(drawing, $"""<a:ext cx="{ImageFixtures.AnchorExtentEmu}" cy="{ImageFixtures.AnchorExtentEmu}"/>""")
            .ShouldBe(pictures);
    }

    [Fact]
    public void A_media_part_outside_the_media_directory_is_refused_rather_than_mis_sliced()
    {
        // The guard both READMEs credit with catching the bug this package nearly shipped: a
        // mis-sliced part name gave every drawing relationship a target that resolved to nothing,
        // and a dangling `a:blip/@r:embed` fails neither the parse nor an Excel open — it silently
        // anchors a picture at nothing. So the guard is the only thing standing between a moved
        // media part and a fixture that pins nothing, and until now it had no test of its own.
        MediaSpec inside = ImageFixtures.RasterMedia[0];
        ImageFixtures.FileNameOf(inside).ShouldBe("image1.bmp");

        Should.Throw<ArgumentNullException>(() => ImageFixtures.FileNameOf(null!));

        // xl/image1.bmp shares a prefix with xl/media/ up to the third character, which is what a
        // blind slice would take its length from.
        Should.Throw<ArgumentException>(() => ImageFixtures.FileNameOf(inside with { PartName = "xl/image1.bmp" }))
            .Message.ShouldContain(ImageFixtures.MediaDirectory);
        Should.Throw<ArgumentException>(() => ImageFixtures.FileNameOf(inside with { PartName = "image1.bmp" }));
        Should.Throw<ArgumentException>(() =>
            ImageFixtures.FileNameOf(inside with { PartName = "/xl/media/image1.bmp" }));
    }

    [Fact]
    public void An_unknown_fixture_name_is_refused_by_every_entry_point()
    {
        // Both switches end in a throw and both are reachable from FixtureRegeneration, which
        // walks ImageFixtures.All. A silent default would turn a typo in that list into a fixture
        // written from the wrong generator — with RENDLIO_WRITE_FIXTURES=1 set, over committed
        // bytes.
        Should.Throw<ArgumentOutOfRangeException>(() => ImageFixtures.Build("IMG/no-such-fixture"));
        Should.Throw<ArgumentOutOfRangeException>(() => ImageFixtures.Media("IMG/no-such-fixture"));

        // Case matters: the constants are the part of the contract RepoPaths resolves a directory
        // from, and Windows would happily open a differently-cased one.
        Should.Throw<ArgumentOutOfRangeException>(() => ImageFixtures.Build("img/raster-transcode"));
    }

    private static GraphRunResult Graph(string fixture) =>
        GraphRun.BuildFile(RepoPaths.FixtureInput(fixture));

    private static WorksheetRunResult Run(string fixture) =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture));

    private static byte[] Media(string fixture, string partName)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        using Stream entry = package.GetEntry(partName).ShouldNotBeNull(partName).Open();
        using var buffer = new MemoryStream();
        entry.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Part(string fixture, string partName) =>
        Encoding.UTF8.GetString(Media(fixture, partName));

    private static int Occurrences(string text, string token)
    {
        int count = 0;
        int at = text.IndexOf(token, StringComparison.Ordinal);
        while (at >= 0)
        {
            count++;
            at = text.IndexOf(token, at + token.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
