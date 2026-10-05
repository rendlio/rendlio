namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §5's model shapes as a public surface: <see cref="RichText"/>, <see cref="RichRun"/> and
/// <see cref="RunProperties"/>. What the <em>reader</em> makes of markup belongs to
/// <c>Rendlio.Ooxml.Tests</c>; this pins the contract a consumer compiles against.
/// </summary>
public sealed class RichTextTests
{
    [Fact]
    public void Plain_text_is_one_run_with_no_properties()
    {
        var text = RichText.Plain("label");

        RichRun run = text.Runs.ShouldHaveSingleItem();
        run.Text.ShouldBe("label");

        // Null Props is the whole encoding of "inherit from the cell font" — §5's every-member-
        // nullable record with nothing set would be a second spelling of the same fact.
        run.Props.ShouldBeNull();
    }

    [Fact]
    public void The_empty_string_is_a_shared_instance()
    {
        // §3 asks cells to share RichText references. Every empty string being one object is the
        // cheapest case of that, and a styled-but-empty sheet reaches millions of them.
        RichText.Empty.ShouldBeSameAs(RichText.Empty);
        RichText.Empty.Runs.ShouldHaveSingleItem().Text.ShouldBe(string.Empty);
    }

    [Fact]
    public void Plain_refuses_a_null_string()
    {
        Should.Throw<ArgumentNullException>(() => RichText.Plain(null!));
    }

    [Fact]
    public void Run_properties_compare_by_value_across_all_nine_members()
    {
        // Value equality is what lets a reader collapse an rPr that said nothing onto null, and
        // what a later style-resolution cache would key on.
        var loud = new RunProperties(
            "Consolas",
            14.5,
            true,
            false,
            UnderlineKind.DoubleAccounting,
            true,
            VertAlignKind.Subscript,
            Rgba.FromRgb(0x11_2233u),
            FontScheme.Major);

        loud.ShouldBe(loud with { });
        loud.ShouldNotBe(loud with { SizePt = 14.6 });
        loud.ShouldNotBe(loud with { Underline = UnderlineKind.Double });
        loud.ShouldNotBe(loud with { Color = null });
        loud.ShouldNotBe(loud with { Scheme = FontScheme.Minor });
    }

    [Fact]
    public void A_property_set_to_a_falsy_value_is_not_the_same_as_one_left_unset()
    {
        // The distinction §5's nullability exists for: `false` overrides an inherited bold, `null`
        // inherits it. A model that collapsed them would lose the difference between
        // <b val="0"/> and no <b/> at all.
        var off = new RunProperties(null, null, false, null, null, null, null, null, null);
        var unset = new RunProperties(null, null, null, null, null, null, null, null, null);

        off.ShouldNotBe(unset);
        off.Bold.ShouldBe(false);
        unset.Bold.ShouldBeNull();
    }

    [Fact]
    public void An_underline_of_none_is_not_the_absence_of_an_underline()
    {
        // ST_UnderlineValues' own "none" value: it states "definitely not underlined" and overrides
        // an inherited underline, where a null member inherits it.
        var none = new RunProperties(null, null, null, null, UnderlineKind.None, null, null, null, null);

        none.Underline.ShouldBe(UnderlineKind.None);
        ((int)UnderlineKind.None).ShouldBe(0);
        none.ShouldNotBe(none with { Underline = null });
    }
}
