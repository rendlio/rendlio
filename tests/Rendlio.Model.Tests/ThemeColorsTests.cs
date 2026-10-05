namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.7.2's two pinned tables and the <see cref="ResolvedTheme"/> they fill.
/// </summary>
/// <remarks>
/// The table <em>contents</em> are pinned against the FS document itself by
/// <c>Rendlio.Ooxml.Tests.Fs01ColorTableTests</c>. What is under test here is the shape around
/// them: the dk/lt swap as a mapping, case sensitivity, the unknown-name fallback, and a theme
/// that declares a slot as nothing.
/// </remarks>
public sealed class ThemeColorsTests
{
    [Theory]
    [InlineData(0, ThemeColorSlot.Light1)]
    [InlineData(1, ThemeColorSlot.Dark1)]
    [InlineData(2, ThemeColorSlot.Light2)]
    [InlineData(3, ThemeColorSlot.Dark2)]
    [InlineData(4, ThemeColorSlot.Accent1)]
    [InlineData(5, ThemeColorSlot.Accent2)]
    [InlineData(6, ThemeColorSlot.Accent3)]
    [InlineData(7, ThemeColorSlot.Accent4)]
    [InlineData(8, ThemeColorSlot.Accent5)]
    [InlineData(9, ThemeColorSlot.Accent6)]
    [InlineData(10, ThemeColorSlot.Hyperlink)]
    [InlineData(11, ThemeColorSlot.FollowedHyperlink)]
    public void The_theme_index_maps_with_the_dk_lt_swap(int themeIndex, ThemeColorSlot expected) =>
        ThemeColors.SlotFor(themeIndex).ShouldBe(expected);

    [Fact]
    public void The_swap_is_the_first_four_indices_and_only_those()
    {
        // Spelled as the property that would be lost by "fixing" the table to run straight through:
        // the two dark slots come second in the attribute's order and first in the theme's.
        ThemeColors.SlotFor(0).ShouldBe(ThemeColorSlot.Light1);
        ThemeColors.SlotFor(1).ShouldBe(ThemeColorSlot.Dark1);

        // Index 4 upward is the identity against the enum's own ordering.
        for (int themeIndex = 4; themeIndex < ResolvedTheme.SlotCount; themeIndex++)
        {
            ThemeColors.SlotFor(themeIndex).ShouldBe((ThemeColorSlot)themeIndex);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(12)]
    [InlineData(int.MaxValue)]
    public void A_theme_index_outside_the_table_addresses_no_slot(int themeIndex) =>
        ThemeColors.SlotFor(themeIndex).ShouldBeNull();

    [Fact]
    public void The_theme_index_table_has_one_entry_per_slot_and_no_duplicates()
    {
        ThemeColors.ThemeIndexSlots.Count.ShouldBe(ResolvedTheme.SlotCount);
        ThemeColors.ThemeIndexSlots.ShouldBe(Enum.GetValues<ThemeColorSlot>(), ignoreOrder: true);
    }

    [Fact]
    public void The_system_colour_table_holds_the_fourteen_names_with_no_duplicates()
    {
        ThemeColors.SystemColors.Count.ShouldBe(14);
        ThemeColors.SystemColors.Select(static row => row.Key).Distinct(StringComparer.Ordinal)
            .Count().ShouldBe(14);
        ThemeColors.SystemColors.ShouldAllBe(static row => row.Value.IsOpaque);
    }

    [Fact]
    public void Every_name_in_the_table_resolves_to_its_pinned_value()
    {
        foreach ((string name, Rgba expected) in ThemeColors.SystemColors)
        {
            ThemeColors.TryGetSystemColor(name, out Rgba color).ShouldBeTrue(name);
            color.ShouldBe(expected, name);
        }
    }

    [Theory]
    [InlineData("WindowText")]
    [InlineData("WINDOWTEXT")]
    [InlineData("windowtext")]
    public void A_case_variant_of_a_system_colour_name_is_not_that_name(string value)
    {
        // @val is an XML enumeration token (ST_SystemColorVal) and those are case-sensitive, so a
        // case variant is an unknown name — reported, not quietly accepted.
        ThemeColors.TryGetSystemColor(value, out Rgba color).ShouldBeFalse();

        color.ShouldBe(ThemeColors.UnknownSystemColorFallback);
    }

    [Theory]
    [InlineData("notARealColour")]
    [InlineData("")]
    [InlineData("3dLightShadow")]
    public void An_unknown_system_colour_name_falls_back_to_black(string value)
    {
        // "A @val outside this table → 000000 + W2002", including a @val outside
        // ST_SystemColorVal entirely — a deliberate, reported deviation, because Excel refuses to
        // open such a file at all. The warning is the reader's; the fallback is here.
        ThemeColors.TryGetSystemColor(value, out Rgba color).ShouldBeFalse();

        color.ShouldBe(Rgba.Black);
        ThemeColors.UnknownSystemColorFallback.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void A_null_system_colour_name_is_refused() =>
        Should.Throw<ArgumentNullException>(static () => ThemeColors.TryGetSystemColor(null!, out _));

    [Fact]
    public void A_theme_carries_twelve_slots_and_the_two_latin_typefaces()
    {
        Rgba?[] slots = [.. Enumerable.Range(0, ResolvedTheme.SlotCount).Select(index => (Rgba?)Rgba.FromRgb((uint)index))];

        var theme = new ResolvedTheme(slots, "Cambria", "Calibri");

        theme.Slots.Count.ShouldBe(12);
        theme.Color(ThemeColorSlot.Dark1).ShouldBe(Rgba.FromRgb(0u));
        theme.Color(ThemeColorSlot.FollowedHyperlink).ShouldBe(Rgba.FromRgb(11u));
        theme.MajorLatinTypeface.ShouldBe("Cambria");
        theme.MinorLatinTypeface.ShouldBe("Calibri");
    }

    [Fact]
    public void A_slot_the_theme_declares_nothing_for_is_null()
    {
        // There is no default colour scheme (§6.7.2 names none), so an undeclared slot must read as
        // absent rather than as some invented colour — that absence is what sends the colour to
        // §6.7 rule 5.
        var theme = new ResolvedTheme(new Rgba?[ResolvedTheme.SlotCount], null, null);

        theme.Color(ThemeColorSlot.Accent1).ShouldBeNull();
        theme.MajorLatinTypeface.ShouldBeNull();
        theme.MinorLatinTypeface.ShouldBeNull();
    }

    [Fact]
    public void A_theme_with_the_wrong_number_of_slots_is_refused()
    {
        Should.Throw<ArgumentException>(static () => new ResolvedTheme(new Rgba?[11], null, null));
        Should.Throw<ArgumentNullException>(static () => new ResolvedTheme(null!, null, null));
    }

    [Fact]
    public void A_slot_outside_the_enumeration_is_refused()
    {
        var theme = new ResolvedTheme(new Rgba?[ResolvedTheme.SlotCount], null, null);

        Should.Throw<ArgumentOutOfRangeException>(() => theme.Color((ThemeColorSlot)12));
        Should.Throw<ArgumentOutOfRangeException>(() => theme.Color((ThemeColorSlot)(-1)));
    }
}
