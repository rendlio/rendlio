using System.Collections;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>FS-03 §11.4: which of a workbook's font records is the first that looks like a font.</summary>
public sealed class FontIndexTests
{
    private static readonly FontRecord Plain = FontRecord.Default with { Name = "Calibri", SizePt = 11.0, Color = Rgba.Black, Family = 2 };

    [Theory]
    [InlineData(true, "the very same")]
    [InlineData(true, "the name in capitals")]
    [InlineData(true, "charset 0")]
    [InlineData(true, "another family")]
    [InlineData(true, "a slot of the theme")]
    [InlineData(false, "another typeface")]
    [InlineData(false, "no typeface")]
    [InlineData(false, "charset 1")]
    [InlineData(false, "no family")]
    [InlineData(false, "another size")]
    [InlineData(false, "no size")]
    [InlineData(false, "bold")]
    [InlineData(false, "italic")]
    [InlineData(false, "a line through it")]
    [InlineData(false, "a line under it")]
    [InlineData(false, "raised")]
    [InlineData(false, "another color")]
    [InlineData(false, "no color")]
    [InlineData(false, "the same color from the theme")]
    public void A_font_finds_the_record_that_looks_like_it(bool found, string what)
    {
        FontRecord other = what switch
        {
            "the name in capitals" => Plain with { Name = "CALIBRI" },
            "charset 0" => Plain with { Charset = 0 },
            "another family" => Plain with { Family = 3 },
            "a slot of the theme" => Plain with { Scheme = FontScheme.Minor },
            "another typeface" => Plain with { Name = "Carlito" },
            "no typeface" => Plain with { Name = null },
            "charset 1" => Plain with { Charset = 1 },
            "no family" => Plain with { Family = null },
            "another size" => Plain with { SizePt = 11.5 },
            "no size" => Plain with { SizePt = null },
            "bold" => Plain with { Bold = true },
            "italic" => Plain with { Italic = true },
            "a line through it" => Plain with { Strike = true },
            "a line under it" => Plain with { Underline = UnderlineKind.Double },
            "raised" => Plain with { VertAlign = VertAlignKind.Superscript },
            "another color" => Plain with { Color = Rgba.White },
            "no color" => Plain with { Color = null },
            "the same color from the theme" => Plain with { ColorKind = FontColorKind.Theme },
            _ => Plain,
        };

        new FontIndex([FontRecord.Default, other]).FirstLike(Plain).ShouldBe(found ? 1 : 2);
        new FontIndex([FontRecord.Default, Plain]).FirstLike(other).ShouldBe(found ? 1 : 2);
    }

    [Fact]
    public void The_first_of_several_is_the_one()
    {
        FontRecord bold = Plain with { Bold = true };
        var index = new FontIndex([bold, Plain, Plain, bold, Plain with { Name = "CALIBRI" }]);

        index.FirstLike(Plain with { Scheme = FontScheme.Minor }).ShouldBe(1);
        index.FirstLike(bold).ShouldBe(0);
        index.FirstLike(Plain with { Italic = true }).ShouldBe(index.Count);
    }

    /// <summary>A workbook can have 65,000 fonts and as many cells under a rule: gone through for each of them, the fonts took minutes.</summary>
    [Fact]
    public void The_records_are_gone_through_once_and_not_before_one_is_asked_for()
    {
        var records = new Counted([.. Enumerable.Range(0, 500).Select(static at => Plain with { SizePt = 1.0 + (at / 4.0) })]);
        var index = new FontIndex(records);
        records.Read.ShouldBe(0);

        for (int at = 0; at < records.Count; at++)
        {
            index.FirstLike(Plain with { SizePt = 1.0 + (at / 4.0) }).ShouldBe(at);
        }

        records.Read.ShouldBe(records.Count);
    }

    private sealed class Counted(FontRecord[] records) : IReadOnlyList<FontRecord>
    {
        public int Read { get; private set; }

        public int Count => records.Length;

        public FontRecord this[int index]
        {
            get
            {
                Read++;
                return records[index];
            }
        }

        public IEnumerator<FontRecord> GetEnumerator() => Enumerable.Range(0, Count).Select(at => this[at]).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
