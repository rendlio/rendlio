using System.Buffers.Binary;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Ir.Tests;

namespace Rendlio.Text.Tests;

/// <summary>
/// Font collections (<c>.ttc</c>): each font of one is a font like any other, found by its own names, drawn
/// and embedded as a file of its own (FS-06 §1).
/// </summary>
public sealed class SfntCollectionTests
{
    private static readonly FixtureFace Digits =
        new("digits.ttf", "Rendlio Fixture Digits", Bold: false, Italic: false, FsType: 0, OutlineUnits: 300);

    private static readonly FixtureFace Cjk =
        new("cjk.ttf", TextFixtures.CjkFamily, Bold: false, Italic: false, FsType: 0, TextFixtures.CjkCoverage, OutlineUnits: 400);

    private static readonly FixtureFace CjkBold = Cjk with { Bold = true, OutlineUnits = 450 };

    [Fact]
    public void Each_font_comes_out_with_the_tables_it_was_put_in_with()
    {
        byte[][] fonts = [TextFixtures.Font(Digits), TextFixtures.Font(Cjk), CffFace.Font()];
        byte[] collection = SyntheticSfnt.Collection(fonts);

        // The writer keeps a table once that two fonts have, so the fonts lie across each other in the file.
        collection.Length.ShouldBeLessThan(fonts.Sum(static font => font.Length));
        SfntCollection.IsCollection(collection).ShouldBeTrue();
        SfntCollection.Count(collection).ShouldBe(3);
        for (int index = 0; index < fonts.Length; index++)
        {
            // Not only the same tables: the file it was, but for the padding at the end of an .otf's table.
            SfntCollection.Font(collection, index).ShouldBe(fonts[index], $"font {index}");
        }
    }

    [Fact]
    public void A_file_that_is_one_font_is_no_collection()
    {
        SfntCollection.IsCollection(TextFixtures.Font(Cjk)).ShouldBeFalse();
        SfntCollection.IsCollection("ttc"u8).ShouldBeFalse();
        SfntCollection.IsCollection([]).ShouldBeFalse();
    }

    [Fact]
    public void A_family_is_found_in_the_collection_that_has_it_and_is_a_file_of_its_own()
    {
        byte[] font = TextFixtures.Font(Cjk);
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("fonts.ttc", SyntheticSfnt.Collection(TextFixtures.Font(Digits), font, TextFixtures.Font(CjkBold)));
        using var run = new ShaperRun(TestOptions.WithFontsDirectory(directory.Path));

        ShapedLine regular = run.Shape(ShapedRuns.Of("中文", Cjk.Family));
        ShapedLine bold = run.Shape(ShapedRuns.Of("中文", Cjk.Family, bold: true));

        // Two fonts of one file: two ids, two digests, no made-up bold.
        ResolvedFont used = run.Resolver.GetFace(regular.Ops.ShouldHaveSingleItem().FontId);
        ResolvedFont usedBold = run.Resolver.GetFace(bold.Ops.ShouldHaveSingleItem().FontId);
        used.Source.ShouldBe(FontSource.UserDir);
        used.FontBytes.ShouldBe(font);
        used.SourceSha256.ShouldBe(Convert.ToHexString(SHA256.HashData(font)).ToLowerInvariant());
        usedBold.UsedBold.ShouldBeTrue();
        usedBold.Synthetic.ShouldBe(SyntheticStyle.None);
        usedBold.SourceSha256.ShouldNotBe(used.SourceSha256);
        run.Report.Warnings.ShouldBeEmpty();

        // And each of the readers behind gets the font that was meant: the two differ in their squares.
        Side(used).ShouldBe(400);
        Side(usedBold).ShouldBe(450);
        IReadOnlyList<FontSubset> subsets = new FontSubsetter(run.Resolver, run.Builder).SubsetAll(run.Shaper.Usage, TestLocations.Cell);
        subsets.Count.ShouldBe(2);
        subsets[0].SubsetTag.ShouldNotBe(subsets[1].SubsetTag);

        static double Side(ResolvedFont font)
        {
            GlyphOutlineSource.TryOpen(font, out GlyphOutlineSource? outlines).ShouldBeTrue();
            return outlines.ShouldNotBeNull().Outline(1, 1000.0).SelectMany(static segment => segment.Args).Max();
        }
    }

    [Fact]
    public void A_damaged_font_of_a_collection_costs_itself_and_not_its_neighbours()
    {
        // The middle one names a cmap past the end of the file.
        byte[] collection = SyntheticSfnt.Collection(TextFixtures.Font(Digits), TextFixtures.Font(Cjk), TextFixtures.Font(CjkBold));
        int directory = (int)BinaryPrimitives.ReadUInt32BigEndian(collection.AsSpan(16));
        int record = directory + SyntheticSfnt.OffsetTableLength + SyntheticSfnt.DirectoryRecordLength;
        collection.AsSpan(record, 4).SequenceEqual("cmap"u8).ShouldBeTrue();
        collection = SyntheticSfnt.PatchUInt32(collection, record + 8, 0x7FFF_FFF0);
        using TempFontDirectory folder = TempFontDirectory.Create().With("fonts.ttc", collection);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(folder.Path));

        run.Resolve(Digits.Family).Source.ShouldBe(FontSource.UserDir);
        run.Resolve(Cjk.Family).UsedBold.ShouldBeTrue("the bold one is all that is left of the family");
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem()
            .Message.ShouldBe("Font file 'fonts.ttc#1' in fonts directory could not be read; ignored.");
    }

    [Fact]
    public void The_font_list_names_each_font_and_where_in_the_file_it_is()
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("fonts.ttc", SyntheticSfnt.Collection(TextFixtures.Font(Digits), TextFixtures.Font(CjkBold)));
        string file = Path.Combine(directory.Path, "fonts.ttc");

        new ResolverRun(TestOptions.WithFontsDirectory(directory.Path)).Resolver.Inventory()
            .Where(static face => face.Source == FontSource.UserDir)
            .Select(static face => (face.Family, face.Bold, face.Location))
            .ShouldBe([(Digits.Family, false, file + "#0"), (CjkBold.Family, true, file + "#1")]);
    }

    /// <summary>What a header says that a file does not hold.</summary>
    public static TheoryData<string, int, uint> Headers() => new()
    {
        { "no fonts", 8, 0 },
        { "more fonts than offsets", 8, 900 },
        { "four thousand million fonts", 8, uint.MaxValue },
        { "a directory past the end", 12, 0xFFFF_FFF0 },
        { "a directory that starts in the last bytes", 12, 0 },
    };

    [Theory]
    [MemberData(nameof(Headers))]
    public void A_header_that_does_not_fit_its_file_is_refused(string what, int at, uint value)
    {
        byte[] collection = SyntheticSfnt.Collection(TextFixtures.Font(Cjk));
        byte[] broken = SyntheticSfnt.PatchUInt32(collection, at, value == 0 && at == 12 ? (uint)collection.Length - 4 : value);

        Should.Throw<SfntFormatException>(() => SfntCollection.Font(broken, 0), what);

        // In a folder it is a warning and the next font.
        using TempFontDirectory directory = TempFontDirectory.Create().With("broken.ttc", broken).With(Digits);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));
        run.Resolve(Digits.Family).Source.ShouldBe(FontSource.UserDir);
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem().Message.ShouldContain("'broken.ttc");
    }

    [Fact]
    public void Every_cut_of_a_collection_is_refused_or_read_and_never_ends_in_another_failure()
    {
        byte[] collection = SyntheticSfnt.Collection(TextFixtures.Font(Digits), TextFixtures.Font(Cjk));
        for (int length = 0; length < collection.Length; length++)
        {
            byte[] cut = collection[..length];
            if (!SfntCollection.IsCollection(cut))
            {
                length.ShouldBeLessThan(4);
                continue;
            }

            // The second font's tables end the file, so no cut leaves it whole.
            Should.Throw<SfntFormatException>(() => SfntCollection.Font(cut, 1), $"{length} bytes");
        }
    }

    [Fact]
    public void Tables_that_lie_over_each_other_do_not_make_a_font_larger_than_the_file()
    {
        // 4,000 records, each of them the whole file: 260 MB out of 65 KB.
        const int Records = 4_000;
        byte[] file = new byte[16 + SyntheticSfnt.OffsetTableLength + (Records * SyntheticSfnt.DirectoryRecordLength)];
        BinaryPrimitives.WriteUInt32BigEndian(file, SyntheticSfnt.CollectionVersion);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12), 16);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(16), SyntheticSfnt.TrueTypeVersion);
        BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(20), Records);
        for (int record = 0; record < Records; record++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(
                file.AsSpan(16 + SyntheticSfnt.OffsetTableLength + (record * SyntheticSfnt.DirectoryRecordLength) + 12),
                (uint)file.Length);
        }

        Should.Throw<SfntFormatException>(() => SfntCollection.Font(file, 0)).Message.ShouldContain("together");
    }

    [Fact]
    public void A_number_the_collection_does_not_have_is_the_callers_mistake()
    {
        byte[] collection = SyntheticSfnt.Collection(TextFixtures.Font(Cjk));

        Should.Throw<ArgumentOutOfRangeException>(() => SfntCollection.Font(collection, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => SfntCollection.Font(collection, -1));
    }

    [Fact]
    public void A_face_whose_own_name_was_asked_for_goes_before_one_that_only_shares_the_familys()
    {
        // Yu Gothic: the light, the medium and the regular weight all say "Yu Gothic" in name ID 16, and only
        // the regular one in ID 1. The light one's file comes first. Excel takes the regular one.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("a-light.ttf", Weight("Rendlio Gothic Light"))
            .With("b-medium.ttf", Weight("Rendlio Gothic Medium"))
            .With("c-regular.ttf", Weight("Rendlio Gothic"));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve("Rendlio Gothic").FontBytes.ShouldBe(Weight("Rendlio Gothic"));
        run.Resolve("Rendlio Gothic Light").FontBytes.ShouldBe(Weight("Rendlio Gothic Light"));

        // Without the regular one the family is still there.
        File.Delete(Path.Combine(directory.Path, "c-regular.ttf"));
        new ResolverRun(TestOptions.WithFontsDirectory(directory.Path)).Resolve("Rendlio Gothic")
            .FontBytes.ShouldBe(Weight("Rendlio Gothic Light"));

        static byte[] Weight(string name) => TextFixtures.FaceNamed(SyntheticSfnt.NameTable(
            TextFixtures.WindowsName(1, name),
            TextFixtures.WindowsName(16, "Rendlio Gothic")));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void With_the_systems_fonts_a_family_prints_in_its_own_weight_though_the_light_one_comes_first(
        bool bold,
        bool italic)
    {
        // Segoe UI and Candara: Windows hands out the faces of a family by weight, the light ones first, and
        // Candara Light is even "Candara" by name ID 1 in its Macintosh record.
        FakeSystemFontSource platform = new FakeSystemFontSource()
            .WithBytes("Rendlio Sans#0", Face("Rendlio Sans Light", 300, false, false))
            .WithBytes("Rendlio Sans#1", Face("Rendlio Sans Light", 300, false, true))
            .WithBytes("Rendlio Sans#2", Face("Rendlio Sans", 400, false, false))
            .WithBytes("Rendlio Sans#3", Face("Rendlio Sans", 400, false, true))
            .WithBytes("Rendlio Sans#4", Face("Rendlio Sans", 700, true, false))
            .WithBytes("Rendlio Sans#5", Face("Rendlio Sans", 700, true, true));
        var run = new ResolverRun(TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });

        ResolvedFont resolved = run.Resolve("Rendlio Sans", bold, italic);

        resolved.Source.ShouldBe(FontSource.System);
        resolved.FontBytes.ShouldBe(Face("Rendlio Sans", bold ? 700 : 400, bold, italic));
        run.Resolve("Rendlio Sans Light", false, italic).FontBytes
            .ShouldBe(Face("Rendlio Sans Light", 300, false, italic));
        run.Report.Warnings.ShouldBeEmpty();

        static byte[] Face(string name, int weight, bool bold, bool italic) => TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(
                TextFixtures.MacintoshName(1, "Rendlio Sans"),
                TextFixtures.WindowsName(1, name),
                TextFixtures.WindowsName(16, "Rendlio Sans")),
            fsSelection: (bold ? 0x20 : 0) | (italic ? 0x01 : 0) | (bold || italic ? 0 : 0x40),
            macStyle: (bold ? 1 : 0) | (italic ? 2 : 0),
            weightClass: weight);
    }

    [Fact]
    public void A_font_with_names_in_two_languages_answers_to_both_and_is_shown_in_English()
    {
        // Microsoft JhengHei declares its Chinese name before the English one.
        const int Taiwan = 0x0404;
        byte[] face = TextFixtures.FaceNamed(SyntheticSfnt.NameTable(
            (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsBmpEncoding, Taiwan, 1, SyntheticSfnt.Utf16("固定黑體")),
            TextFixtures.WindowsName(1, "Rendlio Hei")));
        using TempFontDirectory directory = TempFontDirectory.Create().With("face.ttf", face);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve("固定黑體").Source.ShouldBe(FontSource.UserDir);
        run.Resolve("Rendlio Hei").Source.ShouldBe(FontSource.UserDir);
        run.Resolver.Inventory()[0].Family.ShouldBe("Rendlio Hei");
    }
}
