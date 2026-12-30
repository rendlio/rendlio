using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>IMG/anchored-pictures</c>' committed bytes, held to <see cref="ImageFixtures"/> and to the
/// fixture's README: the package, its three media parts, and the FS-03 §14.1 facts the reader puts
/// on each of its eight frames.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a census of its own.</b> <see cref="ImageFixtureTests"/> walks <see cref="ImageFixtures.All"/>,
/// whose four packages share one shape — one sheet, one drawing, one <c>oneCellAnchor</c> per media
/// part at 72 pt — and half of its assertions are about that shape. This package has two sheets,
/// three anchor kinds and three media parts embedded by eight frames, so it would red those
/// assertions for being what it was built to be; it joins <see cref="ImageFixtures.Generated"/> for
/// regeneration and is held to its own README here instead.
/// </para>
/// <para>
/// <b>The drawing is asserted through the reader, not through the markup.</b> The README's table is
/// §14.1's input, and the claim worth pinning is that the model carries the facts the picture arm
/// grades — the turn on one frame, the crop on another, the two absences, and nothing on the rest.
/// </para>
/// </remarks>
public sealed class AnchoredPicturesFixtureTests
{
    private const string Fixture = ImageFixtures.AnchoredPictures;

    /// <summary>The package's parts, in the order the generator stores them.</summary>
    private static readonly string[] Parts =
    [
        "[Content_Types].xml",
        "_rels/.rels",
        "xl/workbook.xml",
        "xl/_rels/workbook.xml.rels",
        "xl/styles.xml",
        "xl/worksheets/sheet1.xml",
        "xl/worksheets/_rels/sheet1.xml.rels",
        "xl/worksheets/sheet2.xml",
        "xl/worksheets/_rels/sheet2.xml.rels",
        "xl/drawings/drawing1.xml",
        "xl/drawings/_rels/drawing1.xml.rels",
        "xl/drawings/drawing2.xml",
        "xl/drawings/_rels/drawing2.xml.rels",
        "xl/media/image1.png",
        "xl/media/image2.jpeg",
        "xl/media/image3.png",
    ];

    [Fact]
    public void The_committed_bytes_are_the_generators()
    {
        // The tests read the committed bytes, not freshly generated ones; this keeps the two equal.
        File.ReadAllBytes(RepoPaths.FixtureInput(Fixture)).ShouldBe(ImageFixtures.Build(Fixture));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_generator_reproduces_the_committed_bytes_under_any_current_culture(string culture)
    {
        // Every number in the drawing — an EMU offset, a 1800000 turn, a 25000 inset — is formatted
        // by the generator, so a culture-sensitive spelling would reach main green and red on the
        // first machine that regenerated the fixture under another locale.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            File.ReadAllBytes(RepoPaths.FixtureInput(Fixture)).ShouldBe(ImageFixtures.Build(Fixture), culture);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Every_part_is_where_the_README_says_stored_and_dated_1980()
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(Fixture));

        package.Entries.Select(static entry => entry.FullName).ShouldBe(Parts);

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            // Stored, so the committed bytes are the generator's and no deflater's (FS-00 §3 R4).
            entry.CompressedLength.ShouldBe(entry.Length, entry.FullName);
            entry.LastWriteTime.DateTime.ShouldBe(new DateTime(1980, 1, 1), entry.FullName);
        }

        new FileInfo(RepoPaths.FixtureInput(Fixture)).Length.ShouldBeLessThan(200 * 1024);
    }

    /// <summary>Each media part is the payload the README tables, byte count and digest.</summary>
    /// <param name="part">The part name.</param>
    /// <param name="length">Its byte count.</param>
    /// <param name="sha256">Its SHA-256, lower-case hex — the digest FS-08 §3's <c>images[]</c> carries.</param>
    [Theory]
    [InlineData("xl/media/image1.png", 86, "a66289678879185a57f7dfb3ba109e179b6ec4055336b1d9b616b2e59327c566")]
    [InlineData("xl/media/image2.jpeg", 331, "75663559eeb24349d94f67ab236e5213b7fbf64a00e5e8a22b9a98bf84dbc503")]
    [InlineData("xl/media/image3.png", 82, "f41d16af12631c91bf16091d4ed0ebcd9dab7331836a79e77a7d0eb938618276")]
    public void Every_media_part_is_the_payload_the_README_tables(string part, int length, string sha256)
    {
        byte[] bytes = Media(part);

        bytes.Length.ShouldBe(length, part);
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant().ShouldBe(sha256, part);
    }

    [Fact]
    public void The_media_parts_are_the_generators_named_payloads()
    {
        // The README names each payload by the generator member that writes it.
        Media("xl/media/image1.png").ShouldBe(ImageFixtures.AlphaPng());
        Media("xl/media/image2.jpeg").ShouldBe(ImageFixtures.GreyJpeg());
        Media("xl/media/image3.png").ShouldBe(LayoutFixtures.Png());
    }

    [Fact]
    public void The_JPEG_is_the_payload_PDF_image_jpeg_passthrough_carries()
    {
        // One 8 × 8 grey JPEG in the tree, not two that happen to agree: that fixture's README
        // tables every segment, and this one points at it rather than repeating the table.
        string ir = Path.Combine(RepoPaths.Fixture("PDF/image-jpeg-passthrough"), "input.ir.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(ir));
        JsonElement image = document.RootElement.GetProperty("images")[0];

        image.GetProperty("codec").GetString().ShouldBe("jpeg");
        Convert.FromBase64String(image.GetProperty("bytes").GetString().ShouldNotBeNull())
            .ShouldBe(Media("xl/media/image2.jpeg"));
    }

    [Fact]
    public void The_reader_puts_each_pictures_facts_on_its_frame()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureInput(Fixture), governor);
        WorkbookModel workbook = WorkbookIntakeReader.ReadWithoutReport(package, governor).Workbook;

        workbook.Sheets.Select(static sheet => sheet.Name).ShouldBe([ImageFixtures.PicturesSheet, ImageFixtures.BreakSheet]);

        IReadOnlyList<DrawingFrame> pictures = workbook.Sheets[0].Drawings;
        pictures.Select(static frame => frame.Name).ShouldBe(
        [
            "Alpha PNG",
            "Grey JPEG",
            "Alpha PNG again",
            "Hidden picture",
            "Unprinted picture",
            "Turned JPEG",
            "Cropped PNG",
        ]);

        pictures.ShouldAllBe(static frame => frame.Kind == DrawingFrameKind.Picture && frame.Source == PictureSource.Embedded);
        pictures.Select(static frame => frame.ImagePartName).ShouldBe(
        [
            "xl/media/image1.png",
            "xl/media/image2.jpeg",
            "xl/media/image1.png",
            "xl/media/image1.png",
            "xl/media/image1.png",
            "xl/media/image2.jpeg",
            "xl/media/image1.png",
        ]);
        pictures.Select(static frame => frame.Anchor.Kind).ShouldBe(
        [
            DrawingAnchorKind.OneCell,
            DrawingAnchorKind.TwoCell,
            DrawingAnchorKind.Absolute,
            DrawingAnchorKind.TwoCell,
            DrawingAnchorKind.TwoCell,
            DrawingAnchorKind.TwoCell,
            DrawingAnchorKind.TwoCell,
        ]);

        // The two absences, each on its own frame and on no other.
        pictures.Select(static frame => frame.Hidden).ShouldBe([false, false, false, true, false, false, false]);
        pictures.Select(static frame => frame.PrintsWithSheet).ShouldBe([true, true, true, true, false, true, true]);

        // §14.1's constructs: every picture states an a:xfrm, so every one carries a transform — a
        // turn on one alone, and on each the extent the generator authored it at, 112.5 × 40 pt — and
        // the crop is on one alone. The stretch with its empty fillRect, the rect preset and the
        // picture locks every frame states are none of them.
        var authored = new EmuVector(1_428_750, 508_000);
        var upright = new PictureTransform(0, FlipHorizontal: false, FlipVertical: false, authored);
        pictures.Select(static frame => frame.Transform).ShouldBe(
        [
            upright,
            upright,
            upright,
            upright,
            upright,
            new PictureTransform(1_800_000, FlipHorizontal: false, FlipVertical: false, authored),
            upright,
        ]);
        pictures.Select(static frame => frame.Crop).ShouldBe(
            [null, null, null, null, null, null, new PictureCrop(25_000, 0, 0, 0)]);
        pictures.ShouldAllBe(static frame => !frame.Tiled && frame.Constructs == null);

        DrawingFrame split = workbook.Sheets[1].Drawings.ShouldHaveSingleItem();
        split.Name.ShouldBe("Split PNG");
        split.ImagePartName.ShouldBe("xl/media/image3.png");
        split.Anchor.From.ShouldBe(new DrawingAnchorCell(Col1: 2, ColOffsetEmu: 0, Row1: 9, RowOffsetEmu: 0));
        split.Anchor.To.ShouldBe(new DrawingAnchorCell(Col1: 4, ColOffsetEmu: 0, Row1: 13, RowOffsetEmu: 0));
        split.Transform.ShouldBe(upright with { Extent = new EmuVector(1_428_750, 1_016_000) });
        split.Crop.ShouldBeNull();
        split.Constructs.ShouldBeNull();
    }

    private static byte[] Media(string partName)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(Fixture));
        using Stream entry = package.GetEntry(partName).ShouldNotBeNull(partName).Open();
        using var buffer = new MemoryStream();
        entry.CopyTo(buffer);
        return buffer.ToArray();
    }
}
