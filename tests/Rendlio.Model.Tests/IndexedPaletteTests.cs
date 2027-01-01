namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.7.1's legacy palette: the 66 addressable indices, the two system ones that are not
/// table entries, and the <c>indexedColors</c> override's "from index 0 upward, missing tail keeps
/// the defaults" rule.
/// </summary>
/// <remarks>
/// The 64 default values themselves are pinned against the FS document — not against a second
/// hand copy — by <c>Rendlio.Ooxml.Tests.Fs01ColorTableTests</c>, which reads §6.7.1's markdown
/// table. What is under test here is the behaviour around that table.
/// </remarks>
public sealed class IndexedPaletteTests
{
    /// <summary>Every index §6.7.1 addresses, and the two either side of the range.</summary>
    public static TheoryData<int> TableIndices
    {
        get
        {
            var data = new TheoryData<int>();
            for (int index = 0; index < IndexedPalette.TableSize; index++)
            {
                data.Add(index);
            }

            return data;
        }
    }

    [Fact]
    public void The_table_holds_sixty_four_opaque_entries()
    {
        IndexedPalette.Default.Table.Count.ShouldBe(64);
        IndexedPalette.TableSize.ShouldBe(64);

        IndexedPalette.Default.Table.ShouldAllBe(static color => color.IsOpaque);
    }

    [Fact]
    public void The_first_sixteen_entries_are_two_copies_of_the_same_eight()
    {
        // §6.7.1's table duplicates 0-7 at 8-15. That is in the format, and it is exactly the
        // shape a transcription slip would produce, so it is asserted rather than assumed.
        for (int index = 0; index < 8; index++)
        {
            IndexedPalette.Default.Table[index + 8].ShouldBe(IndexedPalette.Default.Table[index]);
        }
    }

    [Theory]
    [MemberData(nameof(TableIndices))]
    public void Every_table_index_resolves_to_its_entry_in_both_contexts(int index)
    {
        IndexedPalette.Default.TryGetColor(index, ColorContext.TextOrBorder, out Rgba text).ShouldBeTrue();
        IndexedPalette.Default.TryGetColor(index, ColorContext.FillBackground, out Rgba fill).ShouldBeTrue();

        // Only 64 is context-sensitive, and it is not a table index.
        text.ShouldBe(IndexedPalette.Default.Table[index]);
        fill.ShouldBe(text);
    }

    [Fact]
    public void Index_sixty_four_is_black_except_as_a_fill_background()
    {
        // "Index 64 = system foreground → FF000000 (as fill bgColor: opaque white FFFFFFFF)."
        IndexedPalette.Default
            .TryGetColor(IndexedPalette.SystemForegroundIndex, ColorContext.TextOrBorder, out Rgba text)
            .ShouldBeTrue();
        IndexedPalette.Default
            .TryGetColor(IndexedPalette.SystemForegroundIndex, ColorContext.FillBackground, out Rgba fill)
            .ShouldBeTrue();

        text.ShouldBe(Rgba.Black);
        fill.ShouldBe(Rgba.White);
    }

    [Fact]
    public void Index_sixty_five_is_white_in_every_context()
    {
        // "index 65 = system background → FFFFFFFF" — with no context clause, unlike 64.
        foreach (ColorContext context in Enum.GetValues<ColorContext>())
        {
            IndexedPalette.Default
                .TryGetColor(IndexedPalette.SystemBackgroundIndex, context, out Rgba color)
                .ShouldBeTrue(context.ToString());

            color.ShouldBe(Rgba.White, context.ToString());
        }
    }

    [Theory]
    [InlineData(77, 0x00_0000u)]
    [InlineData(78, 0xFF_FFFFu)]
    [InlineData(79, 0x00_0000u)]
    [InlineData(80, 0xFF_FFE1u)]
    [InlineData(81, 0x00_0000u)]
    public void The_colours_of_charts_and_comments_stand_above_the_palette(int index, uint colour)
    {
        // Excel's own prints of 1 January 2027, as the colour of a text and of a fill. 81 stands in styles.xml
        // for the text of every comment.
        foreach (ColorContext context in Enum.GetValues<ColorContext>())
        {
            IndexedPalette.WithOverride([Rgba.White]).TryGetColor(index, context, out Rgba resolved).ShouldBeTrue();
            resolved.ShouldBe(Rgba.FromRgb(colour), context.ToString());
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(66)]
    [InlineData(76)]
    [InlineData(82)]
    [InlineData(int.MaxValue)]
    public void An_index_that_is_no_colour_addresses_nothing(int index)
    {
        // "Any other index above 65 → W2005 + context default." The palette reports the miss; the
        // substitution and the warning are the resolver's and the reader's.
        IndexedPalette.Default.TryGetColor(index, ColorContext.TextOrBorder, out Rgba color).ShouldBeFalse();

        color.ShouldBe(default(Rgba));
        IndexedPalette.MaxIndex.ShouldBe(65);
    }

    [Fact]
    public void An_override_replaces_from_index_zero_upward_and_leaves_the_tail_alone()
    {
        Rgba[] declared = [Rgba.FromRgb(0x10_2030u), Rgba.FromRgb(0x20_3040u), Rgba.FromRgb(0x30_4050u)];

        var palette = IndexedPalette.WithOverride(declared);

        palette.Table[0].ShouldBe(declared[0]);
        palette.Table[1].ShouldBe(declared[1]);
        palette.Table[2].ShouldBe(declared[2]);

        // The tail keeps the defaults, which is the half of the rule an implementation that
        // rebuilt the whole table from the override would get wrong.
        for (int index = declared.Length; index < IndexedPalette.TableSize; index++)
        {
            palette.Table[index].ShouldBe(IndexedPalette.Default.Table[index], $"index {index}");
        }
    }

    [Fact]
    public void An_override_of_index_zero_leaves_its_duplicate_at_index_eight_standing()
    {
        // Default[0] and Default[8] are both 000000, so an override of the first is only
        // falsifiable against the second — and this is the assertion that proves the replacement
        // is positional rather than by value.
        var palette = IndexedPalette.WithOverride([Rgba.FromRgb(0x10_2030u)]);

        palette.Table[0].ShouldBe(Rgba.FromRgb(0x10_2030u));
        palette.Table[8].ShouldBe(Rgba.Black);
    }

    [Fact]
    public void An_empty_override_is_the_default_palette()
    {
        // A styles.xml with <colors><indexedColors/></colors> replaces nothing.
        IndexedPalette.WithOverride([]).ShouldBeSameAs(IndexedPalette.Default);
    }

    [Fact]
    public void An_override_longer_than_the_table_drops_its_extra_entries()
    {
        // §6.7.1 gives the override the palette to replace, and 64/65 are system colours rather
        // than palette entries (FS-01 OPEN-21). Dropping is the documented reading; the assertion
        // is that it does not throw and does not reach the system pair.
        Rgba[] declared = [.. Enumerable.Repeat(Rgba.FromRgb(0x12_3456u), IndexedPalette.TableSize + 4)];

        var palette = IndexedPalette.WithOverride(declared);

        palette.Table.Count.ShouldBe(IndexedPalette.TableSize);
        palette.TryGetColor(IndexedPalette.SystemForegroundIndex, ColorContext.TextOrBorder, out Rgba system)
            .ShouldBeTrue();
        system.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void An_override_entry_is_stored_opaque()
    {
        // §6.7 resolves every colour opaque, and rgbColor/@rgb carries an alpha nibble pair the
        // section ignores.
        var palette = IndexedPalette.WithOverride([new Rgba(0x1122_3300u)]);

        palette.Table[0].ShouldBe(Rgba.FromRgb(0x11, 0x22, 0x33));
        palette.Table[0].IsOpaque.ShouldBeTrue();
    }

    [Fact]
    public void A_null_override_is_refused() =>
        Should.Throw<ArgumentNullException>(static () => IndexedPalette.WithOverride(null!));

    [Fact]
    public void The_FS_02_hand_off_is_the_last_fifty_six_entries()
    {
        // Excel's [Color1] is index 8 and [Color56] index 63 (FS-02 §14, measured).
        IndexedPalette.LegacyHandoffSize.ShouldBe(56);
        IndexedPalette.Default.Legacy.ShouldBe(IndexedPalette.Default.Table.Skip(8));
        IndexedPalette.Default.Legacy[10 - 1].ShouldBe(Rgba.FromRgb(0x00_8000u), "[Color10]");
    }

    [Fact]
    public void The_FS_02_hand_off_carries_the_override()
    {
        IndexedPalette palette = OverrideUpTo(8);

        palette.Legacy[0].ShouldBe(palette.Table[8]);
        palette.Legacy[0].ShouldBe(Rgba.FromRgb(0x10_2008u));
        palette.Legacy[1].ShouldBe(IndexedPalette.Default.Table[9]);
    }

    [Fact]
    public void The_model_free_hand_off_carries_the_same_numbers()
    {
        // Rendlio.NumberFormats is a leaf and must never reference Rendlio.Model, so the list that
        // crosses the seam is FS-00 §6's bare uint. Same values, no model type.
        IndexedPalette palette = OverrideUpTo(8);

        palette.LegacyValues.ShouldBe(palette.Legacy.Select(static color => color.Value));
        palette.LegacyValues[0].ShouldBe(0x1020_08FFu);
    }

    /// <summary>A palette whose entries 0 to <paramref name="last"/> are the workbook's own: <c>1020ii</c>.</summary>
    private static IndexedPalette OverrideUpTo(int last) => IndexedPalette.WithOverride(
        [.. Enumerable.Range(0, last + 1).Select(static index => Rgba.FromRgb(0x10_2000u + (uint)index))]);

    [Fact]
    public void The_default_palette_is_one_shared_instance()
    {
        // A workbook's palette is fixed when styles.xml is read; handing out a fresh copy per
        // access would let a consumer believe it could be mutated.
        IndexedPalette.Default.ShouldBeSameAs(IndexedPalette.Default);
        IndexedPalette.Default.Table.ShouldBeSameAs(IndexedPalette.Default.Table);
    }
}
