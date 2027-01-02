namespace Rendlio.Model.Tests;

/// <summary>
/// FS-12 §2, T19: keys that a file can choose so that .NET gives them all one hash, or one place in a table, do not
/// stand in one list. What is counted is how many keys a table holds the new one against.
/// </summary>
public sealed class KeyHashTests
{
    private const int Count = 16_000;

    /// <summary>A size .NET gives a table of so many keys.</summary>
    private const uint Places = 36_353;

    /// <summary>So many keys out of 16,000 never come to one of the places by chance.</summary>
    private const int ByChance = 20;

    /// <summary>What the compiler multiplies with between two members of a record.</summary>
    private const int Step = -1_521_134_295;

    [Fact]
    public void Cells_of_one_remainder_stand_apart()
    {
        List<CellRef> cells = [];
        for (int row = 1; cells.Count < Count; row++)
        {
            int column = (int)(Places - (Hashed(row * Step) % Places));
            if (column <= CellRef.MaxColumn)
            {
                cells.Add(new CellRef(row, column));
            }
        }

        cells.ShouldAllBe(static cell => cell.IsAddressable);
        Longest(cells.Select(static cell => new Pair(cell.Row1, cell.Col1))).ShouldBeGreaterThan(Count - 100);
        Longest(cells).ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void Ranges_of_one_sum_stand_apart()
    {
        CellRange[] ranges =
            [.. Enumerable.Range(1, Count).Select(static at => new CellRange(new CellRef(7, at), new CellRef(Count + 8 - at, CellRef.MaxColumn)))];

        Longest(ranges.Select(static range => new Pairs(new Pair(range.From.Row1, range.From.Col1), new Pair(range.To.Row1, range.To.Col1))))
            .ShouldBe(Count);
        Longest(ranges).ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void Fonts_stand_apart_whose_sizes_have_one_hash()
    {
        // The lower half is the upper one exclusive-or a number: .NET's hash of a double is that number.
        double[] sizes =
        [
            .. Enumerable.Range(0x40260001, Count).Select(static high => BitConverter.Int64BitsToDouble(((long)high << 32) | (uint)(high ^ 0x12345678))),
        ];

        Longest(sizes).ShouldBe(Count);
        Longest(sizes.Select(static size => FontRecord.Default with { SizePt = size })).ShouldBeLessThan(ByChance);
        Longest(sizes.Select(static size => DxfFont.None with { SizePt = size })).ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void Fonts_formats_and_dates_of_one_sum_stand_apart()
    {
        // (first * Step) + second is one number for all of them, and so is what the compiler makes of a record that holds them.
        int[] firsts = [.. Enumerable.Range(1, Count)];
        Longest(firsts.Select(static first => new Pair(first, Beside(first)))).ShouldBe(Count);
        Longest(firsts.Select(static first => FontRecord.Default with { Family = first, Charset = Beside(first) })).ShouldBeLessThan(ByChance);
        Longest(firsts.Select(static first => DxfFont.None with { Family = first, Charset = Beside(first) })).ShouldBeLessThan(ByChance);
        Longest(firsts.Select(static first => new TableDateFilter(2026, 1, 1, 1, first, Beside(first)))).ShouldBeLessThan(ByChance);
        Longest(firsts.Select(static first => CellFormat.Default with { NumberFormatId = first, FontId = Beside(first) })).ShouldBeLessThan(ByChance);

        // With a member between them that is 0.
        Longest(firsts.Select(static first => new Three(first, 0, Beyond(first)))).ShouldBe(Count);
        Longest(firsts.Select(static first => CellAlignment.Default with { Indent = first, TextRotation = Beyond(first) })).ShouldBeLessThan(ByChance);
        Longest(firsts.Select(static first => CellFormat.Default with { Alignment = CellAlignment.Default with { Indent = first, TextRotation = Beyond(first) } }))
            .ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void Crops_rectangles_and_slicers_of_one_sum_stand_apart()
    {
        int[] firsts = [.. Enumerable.Range(1, Count)];
        Longest(firsts.Select(static first => new PictureCrop(0, 0, first, Beside(first)))).ShouldBeLessThan(ByChance);
        Longest(firsts.Select(static first => new GradientRectangle(first, Beside(first), 0, 0))).ShouldBeLessThan(ByChance);
        Longest(firsts.Select(static first => new TableSlicerSource(first, Beside(first), false, false, SlicerNoData.Last))).ShouldBeLessThan(ByChance);

        int[] places = [.. firsts.Select(static first => (int)Places * first)];
        PivotSlicerItem[] items = [];
        Longest(places).ShouldBe(Count);
        Longest(places.Select(number => new PivotSlicerSource(items, number, SlicerNoData.Last))).ShouldBeLessThan(ByChance);
    }

    [Fact]
    public void Equal_records_have_one_hash()
    {
        // 0 and -0 are equal to a record, and so is one number that is no number to another.
        FontRecord font = FontRecord.Default with { Name = new string('a', 3), SizePt = 0.0 };
        (font with { Name = "aaa", SizePt = -0.0 }).ShouldBe(font);
        (font with { Name = "aaa", SizePt = -0.0 }).GetHashCode().ShouldBe(font.GetHashCode());
        (font with { SizePt = double.NaN }).GetHashCode().ShouldBe((font with { SizePt = BitConverter.Int64BitsToDouble(0x7FF8_0000_0000_0001) }).GetHashCode());
        new CellRange(new CellRef(1, 2), new CellRef(3, 4)).GetHashCode().ShouldBe(new CellRange(new CellRef(1, 2), new CellRef(3, 4)).GetHashCode());
    }

    private static uint Hashed(int hash) => (uint)hash;

    private static int Beside(int first) => unchecked(-first * Step);

    private static int Beyond(int first) => unchecked(-first * Step * Step);

    /// <summary>How many of the keys a table holds a new one against where the most of them stand.</summary>
    private static int Longest<T>(IEnumerable<T> keys)
        where T : notnull =>
        keys.GroupBy(static key => (uint)EqualityComparer<T>.Default.GetHashCode(key) % Places).Max(static list => list.Count());

    /// <summary>Two whole numbers, with the hash the compiler makes.</summary>
    private readonly record struct Pair(int First, int Second);

    private readonly record struct Pairs(Pair First, Pair Second);

    private readonly record struct Three(int First, int Second, int Third);
}
