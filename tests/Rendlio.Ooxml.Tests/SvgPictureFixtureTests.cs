using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>IMG/svg-icons</c>' and <c>IMG/svg-fallback</c>'s committed bytes, held to
/// <see cref="ImageFixtures"/> and to the fixtures' READMEs (RE-1254): the packages, their media
/// parts, and the reading FS-01 §2.1.1's file shape gets from the drawing reader.
/// </summary>
/// <remarks>
/// A census of their own for <see cref="AnchoredPicturesFixtureTests"/>' reason: neither has the
/// one-picture-per-part shape <see cref="ImageFixtureTests"/> walks — five pictures share one PNG
/// part in the first, and the second names a part its container does not hold — so they join
/// <see cref="ImageFixtures.Generated"/> for regeneration and are held to their READMEs here.
/// </remarks>
public sealed class SvgPictureFixtureTests
{
    /// <summary>Both fixtures, for the assertions they share.</summary>
    public static TheoryData<string> Fixtures => [ImageFixtures.SvgIcons, ImageFixtures.SvgFallback];

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_committed_bytes_are_the_generators(string fixture)
    {
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(ImageFixtures.Build(fixture), fixture);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_generator_reproduces_the_committed_bytes_under_any_current_culture(string culture)
    {
        // Every EMU offset and extent in the drawings is formatted by the generator, and the SVGs'
        // own numbers are written into their text: a culture-sensitive spelling would reach main green
        // and red on the first machine that regenerated the fixtures under another locale.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            foreach (string fixture in (string[])[ImageFixtures.SvgIcons, ImageFixtures.SvgFallback])
            {
                File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(ImageFixtures.Build(fixture), $"{fixture} under {culture}");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_part_is_stored_dated_1980_and_the_package_small(string fixture)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));

        foreach (ZipArchiveEntry entry in package.Entries)
        {
            entry.CompressedLength.ShouldBe(entry.Length, entry.FullName);
            entry.LastWriteTime.DateTime.ShouldBe(new DateTime(1980, 1, 1), entry.FullName);
        }

        package.GetEntry("xl/theme/theme1.xml").ShouldNotBeNull("§2.1.1's theme hooks need a colour scheme to resolve against");
        new FileInfo(RepoPaths.FixtureInput(fixture)).Length.ShouldBeLessThan(200 * 1024);
    }

    /// <summary>Each media part is the payload its README tables, byte count and digest.</summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="part">The part name.</param>
    /// <param name="length">Its byte count.</param>
    /// <param name="sha256">Its SHA-256, lower-case hex.</param>
    [Theory]
    [InlineData(ImageFixtures.SvgIcons, "xl/media/image1.png", 72, "ef7980db1d9cb1df7952705e6c380fd8be0d435e16bf50e9d496bc33fd24636d")]
    [InlineData(ImageFixtures.SvgIcons, "xl/media/image2.svg", 854, "00f75d7c36f0f2770a79c15e4fd144d940633abac9745528ef42c0d0e68a37cd")]
    [InlineData(ImageFixtures.SvgIcons, "xl/media/image3.svg", 380, "49866a1d2e6ba24edf6903c4aca9613990ec9ed4696ce5ec64b562b6bcfb0aa8")]
    [InlineData(ImageFixtures.SvgIcons, "xl/media/image4.svg", 319, "6b6a8ad7e299a243fd6158c1777fc5ef4e9ef8230909b6c3ae28f9869ee8b506")]
    [InlineData(ImageFixtures.SvgIcons, "xl/media/image5.svg", 360, "bc4cf3bbc65bfe7ea1fe6a522222a849085d23a96f3145103eebc01c13a87ded")]
    [InlineData(ImageFixtures.SvgIcons, "xl/media/image6.svg", 415, "c0c4c70e844a6ee118332eeb5a98c07f878db9c4d3d158cd79e48c62160a9532")]
    [InlineData(ImageFixtures.SvgFallback, "xl/media/image1.png", 72, "7ff7c292b92151ad153044d44286d309b7bec5506256e98723097dead4a4c27f")]
    [InlineData(ImageFixtures.SvgFallback, "xl/media/image2.svg", 372, "f583b17fcc517ae8747dc78ef91587da82fa55f906789a6712c5dfbd3e774e9e")]
    [InlineData(ImageFixtures.SvgFallback, "xl/media/image3.svg", 251, "8596e0bd1b11c96940593e634bbeb3edbea89927cb66aef428f5c0e9b4b6064b")]
    [InlineData(ImageFixtures.SvgFallback, "xl/media/image4.png", 72, "e3348754caf71589ae9fa26fa221cdc9187e47f62e1e63baf98f61c6808ec6e5")]
    public void Every_media_part_is_the_payload_the_README_tables(string fixture, string part, int length, string sha256)
    {
        byte[] bytes = Media(fixture, part).ShouldNotBeNull(part);

        bytes.Length.ShouldBe(length, part);
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant().ShouldBe(sha256, part);
    }

    /// <summary>
    /// The dangling half of <c>IMG/svg-fallback</c>: the drawing's relationships name
    /// <c>xl/media/image5.svg</c> and the container does not hold it.
    /// </summary>
    [Fact]
    public void The_dangling_svg_part_is_declared_and_absent()
    {
        Media(ImageFixtures.SvgFallback, "xl/media/image5.svg").ShouldBeNull();

        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(ImageFixtures.SvgFallback));
        using var rels = new StreamReader(package.GetEntry("xl/drawings/_rels/drawing1.xml.rels").ShouldNotBeNull().Open());
        rels.ReadToEnd().ShouldContain("""Target="../media/image5.svg""");
    }

    [Fact]
    public void The_reader_puts_each_icons_svg_on_its_frame()
    {
        IReadOnlyList<DrawingFrame> pictures = Pictures(ImageFixtures.SvgIcons, ImageFixtures.SvgIconsSheet);

        pictures.Select(static frame => frame.Name).ShouldBe(["Theme Leaf", "Group Steps", "Badge Shapes", "Dashed Frame", "Even-Odd Ring"]);
        pictures.ShouldAllBe(static frame =>
            frame.Kind == DrawingFrameKind.Picture
            && frame.Source == PictureSource.Embedded
            && frame.ImagePartName == "xl/media/image1.png"
            && frame.SvgSource == PictureSource.Embedded
            && frame.Constructs == null);
        pictures.Select(static frame => frame.SvgPartName).ShouldBe(
            ["xl/media/image2.svg", "xl/media/image3.svg", "xl/media/image4.svg", "xl/media/image5.svg", "xl/media/image6.svg"]);
        pictures.ShouldAllBe(static frame => frame.Anchor.Kind == DrawingAnchorKind.OneCell
            && frame.Anchor.Extent == new EmuVector(ImageFixtures.AnchorExtentEmu, ImageFixtures.AnchorExtentEmu));
    }

    [Fact]
    public void The_reader_tells_the_three_fallback_pictures_apart()
    {
        IReadOnlyList<DrawingFrame> pictures = Pictures(ImageFixtures.SvgFallback, ImageFixtures.SvgFallbackSheet);

        pictures.Select(static frame => (frame.Name, frame.Source, frame.ImagePartName, frame.SvgSource, frame.SvgPartName)).ShouldBe(
        [
            ("Gradient Sunrise", PictureSource.Embedded, "xl/media/image1.png", PictureSource.Embedded, "xl/media/image2.svg"),
            ("Text Label", PictureSource.None, null, PictureSource.Embedded, "xl/media/image3.svg"),
            ("Dangling Icon", PictureSource.Embedded, "xl/media/image4.png", PictureSource.Dangling, null),
        ]);
    }

    private static IReadOnlyList<DrawingFrame> Pictures(string fixture, string sheet)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(RepoPaths.FixtureInput(fixture), governor);
        WorkbookModel workbook = WorkbookIntakeReader.ReadWithoutReport(package, governor).Workbook;

        Sheet parsed = workbook.Sheets.ShouldHaveSingleItem();
        parsed.Name.ShouldBe(sheet);
        return parsed.Drawings;
    }

    private static byte[]? Media(string fixture, string partName)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        if (package.GetEntry(partName) is not { } entry)
        {
            return null;
        }

        using Stream stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
