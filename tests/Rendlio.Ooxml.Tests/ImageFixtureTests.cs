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
/// <para><b>These are fixtures written before their implementation</b>, which CONTRIBUTING.md's hard
/// rules require and <c>FEATURE-REGISTRY-TOOLING.md</c> §6.3 dates: both feature rows are due a
/// fixture at gate G1 because M1S and OUT content must be flagged honestly from G1, and neither
/// codec exists yet. So what is asserted here is everything the package is *already* true about —
/// that the drawing and the five media parts reach the graph, unwarned, with their bytes intact —
/// plus, deliberately, that no W4101/W4102 and no <c>F-IMG-*</c> occurrence is produced. That last
/// group is the honest-flagging gap, pinned so that closing it has to change these tests on
/// purpose.</para>
/// <para>Nothing here asserts a pixel. Decoding is the images module's at M1S; what the fixture
/// owes that module is five parts a decoder can be handed, and the magic-byte assertions below are
/// how the committed bytes are held to that independently of the generator.</para>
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

    /// <summary>Fixture, media part, and the bytes that part must start with.</summary>
    public static TheoryData<string, string, byte[]> MediaSignatures => new()
    {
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
        // follows the sheet to the drawing and the drawing to the media. Both are Recorded: their
        // bytes are exposed by id and read by the M1S module, not here (PartRole's own words).
        OpcPartGraph graph = Graph(fixture).Graph.ShouldNotBeNull();

        GraphPart drawing = graph.OfRole(PartRole.Drawing).ToList().ShouldHaveSingleItem();
        drawing.Target.ShouldBe(ImageFixtures.DrawingPart);
        drawing.ReadMode.ShouldBe(PartReadMode.Recorded);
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
    [MemberData(nameof(AllFixtures))]
    public void Reading_the_package_reports_nothing_at_all(string fixture)
    {
        // Exit 0, not exit 1: every relationship type in these packages is one §2.1 lists, so
        // there is no W1009 the way PARSE/workbook-sheets has three, and no §2.2 detect-only part
        // either. A faithful parse of content this milestone does not act on says nothing —
        // which is exactly why the absence of W4101/W4102 below is worth pinning separately.
        WorksheetRunResult result = Run(fixture);

        result.Warnings.ShouldBeEmpty();
        result.ExitCode.ShouldBe(0);
        result.Status.ShouldBe(ReportStatus.Success);
    }

    [Theory]
    [MemberData(nameof(AllFixtures))]
    public void No_codec_warning_and_no_IMG_occurrence_is_produced_yet(string fixture)
    {
        // **The honest-flagging gap, pinned.** FS-01 §2.1 owes W4101 (info, `rendered`) for each
        // transcoded raster and W4102 (warn, `unsupported`, exit 2) for each metafile. Neither
        // code has an emitter, because the images module is M1S and the model has no member for a
        // picture at all — so today these packages are silent about their own subject matter.
        //
        // The template for each code is already registered (ParseWarningsTests pins both), so the
        // only thing missing is the stage that raises them. Asserting the silence is what makes
        // landing that stage red here on purpose rather than leaving these fixtures agreeing with
        // whatever it does.
        WorksheetRunResult result = Run(fixture);

        result.Has(ParseWarnings.ImageTranscoded).ShouldBeFalse();
        result.Has(ParseWarnings.MetafileNotRendered).ShouldBeFalse();
        result.Features.ShouldNotContain(static entry =>
            entry.Id == Features.F_IMG_Transcode || entry.Id == Features.F_IMG_Metafile);

        // What the report *does* carry is the two rendered entries the parse earns: this run is a
        // diagnose-mode envelope (WorksheetRun's own remarks say why), and FS-09 §3 keeps
        // `rendered` out of a convert-mode report but not out of this one. Asserted so the check
        // above is known to be looking at a populated `features` array rather than an empty one.
        result.Features.Select(static entry => (entry.Id, entry.Status)).ShouldBe([
            (Features.F_PARSE_Workbook, FeatureStatus.Rendered),
            (Features.F_PARSE_Worksheet, FeatureStatus.Rendered),
        ]);
    }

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
