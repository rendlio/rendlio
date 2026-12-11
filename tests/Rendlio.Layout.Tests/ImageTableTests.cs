using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="ImageTable"/> — FS-08 §3's <c>images[]</c>: dense 0-based ids in order of first use,
/// one entry per media part, each carrying the part's own bytes and their digest.
/// </summary>
/// <remarks>
/// <see cref="IrValidator"/> refuses a document whose ids are not dense or whose digest is not
/// lower-case hex, so every case here ends by handing the table's entries to it — the table is held
/// to the rule the consumer enforces, not only to the arithmetic it was written with.
/// </remarks>
public sealed class ImageTableTests
{
    [Fact]
    public void Ids_are_dense_and_handed_out_in_order_of_first_use()
    {
        var table = new ImageTable(PictureFramePainterTests.Media());
        MediaImage first = Image("xl/media/image7.png", 1, 2, 3);
        MediaImage second = Image("xl/media/image2.jpeg", 4, 5);
        MediaImage third = Image("xl/media/image1.png", 6);

        // The part names run against the order of use, so a table numbered by name or by
        // dictionary order disagrees with this one.
        table.Use(first).ShouldBe(0);
        table.Use(second).ShouldBe(1);
        table.Use(first).ShouldBe(0);
        table.Use(third).ShouldBe(2);
        table.Use(second).ShouldBe(1);

        table.Images.Select(static image => image.Id).ShouldBe([0, 1, 2]);
        table.Images.Select(static image => image.Bytes.Length).ShouldBe([3, 2, 1]);
        Valid(table);
    }

    [Fact]
    public void An_entry_carries_the_parts_codec_bytes_and_lower_case_digest()
    {
        var table = new ImageTable(PictureFramePainterTests.Media());
        byte[] bytes = [0xFF, 0xD8, 0xFF, 0xD9];

        table.Use(new MediaImage("xl/media/image1.jpeg", "jpeg", bytes, Width: 1, Height: 1, HasAlpha: false));

        IrImage entry = table.Images.ShouldHaveSingleItem();
        entry.Codec.ShouldBe("jpeg");
        entry.Bytes.ShouldBe(bytes);
        entry.Sha256.ShouldBe(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
        entry.Sha256.ShouldBe(entry.Sha256.ToLowerInvariant());
        Valid(table);
    }

    [Fact]
    public void One_part_is_one_entry_however_its_name_is_cased()
    {
        // WorkbookModel.Media compares part names ordinal and case-insensitive, so two spellings of
        // one name are one part — and one entry here, not two copies of the same bytes.
        var table = new ImageTable(PictureFramePainterTests.Media());

        table.Use(Image("xl/media/image1.png", 1)).ShouldBe(0);
        table.Use(Image("XL/MEDIA/IMAGE1.PNG", 1)).ShouldBe(0);

        table.Images.ShouldHaveSingleItem();
    }

    [Fact]
    public void The_table_carries_the_media_it_was_made_over_and_nothing_until_used()
    {
        IReadOnlyDictionary<string, MediaImage> media = PictureFramePainterTests.Media("xl/media/image1.png");
        var table = new ImageTable(media);

        table.Media.ShouldBeSameAs(media);
        table.Images.ShouldBeEmpty();
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(() => new ImageTable(null!));
        Should.Throw<ArgumentNullException>(() => new ImageTable(PictureFramePainterTests.Media()).Use(null!));
    }

    private static MediaImage Image(string part, params byte[] bytes) =>
        new(part, part.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpeg", bytes, Width: 1, Height: 1, HasAlpha: false);

    /// <summary>The table's entries as a one-page document, through FS-08 §7's validator.</summary>
    private static void Valid(ImageTable table)
    {
        var document = new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            Fonts: [],
            Images: [.. table.Images],
            Pages: [new IrPage(612, 792, [.. table.Images.Select(static image => (IrOp)new IrImageOp(image.Id, new IrRect(0, 0, 1, 1)))])]);

        IrValidator.Validate(document).Errors.ShouldBeEmpty();
    }
}
