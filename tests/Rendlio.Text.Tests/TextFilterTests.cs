namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §6 step 1 — character filtering: the two edits it makes, and the far longer list of
/// things it does not.
/// </summary>
public sealed class TextFilterTests
{
    [Theory]
    [InlineData("\u0000")]
    [InlineData("\u0001")]
    [InlineData("\u0008")]
    [InlineData("\u000A")]
    [InlineData("\u000D")]
    [InlineData("\u001B")]
    [InlineData("\u001F")]
    public void Every_C0_control_but_the_tab_is_stripped(string control)
    {
        TextFilter.Filter("A" + control + "B").ShouldBe("AB");
    }

    [Fact]
    public void The_whole_C0_range_except_the_tab_is_stripped()
    {
        string all = string.Concat(Enumerable.Range(0, TextFilter.FirstNonControl).Select(code => (char)code));

        // Every C0 code point in one string: what survives is the tab, as the single space §6.1
        // puts in its place.
        TextFilter.Filter(all).ShouldBe(TextFilter.TabReplacement.ToString());
    }

    [Fact]
    public void A_tab_becomes_one_space_through_the_OPEN_6_constant()
    {
        TextFilter.TabReplacement.ShouldBe(' ');
        TextFilter.Filter("A\tB").ShouldBe("A" + TextFilter.TabReplacement + "B");
    }

    [Fact]
    public void Two_tabs_become_two_spaces_not_one()
    {
        // "replaced by a single U+0020" is per tab, not per run of them: §6.1 says nothing about
        // collapsing whitespace and this stage invents no rule the FS has not written.
        TextFilter.Filter("\t\t").ShouldBe("  ");
    }

    [Fact]
    public void DEL_is_not_a_C0_control_and_survives()
    {
        // FS-06 §6.1 names C0, which is U+0000..U+001F. U+007F is a control in the Unicode general
        // category and is not in that range, so widening the rule to it would be inferring one the
        // FS does not state (CONTRIBUTING.md hard rules). Whether it draws is §6.7's answer.
        TextFilter.Filter("A\u007FB").ShouldBe("A\u007FB");
    }

    [Theory]

    // Decomposed e + combining acute stays two code points; the precomposed one stays one; the fi
    // presentation form stays itself. Normalisation in any direction would change all three.
    [InlineData("e\u0301")]
    [InlineData("\u00E9")]
    [InlineData("\uFB01")]

    // A no-break space is not a C0 control, and neither is a zero-width joiner.
    [InlineData("A\u00A0B")]
    [InlineData("A\u200DB")]

    // Above the BMP: a surrogate pair passes through as it stands.
    [InlineData("A\U0001F600B")]
    public void Nothing_else_is_normalised_or_touched(string text)
    {
        TextFilter.Filter(text).ShouldBe(text);
    }

    [Fact]
    public void Text_that_needs_no_edit_is_returned_unchanged_and_unallocated()
    {
        const string Text = "AV fi";

        // Reference equality, not value equality: the common case must not copy, and a change that
        // started copying would be invisible to a value assertion.
        TextFilter.Filter(Text).ShouldBeSameAs(Text);
    }

    [Fact]
    public void An_empty_run_stays_empty()
    {
        TextFilter.Filter(string.Empty).ShouldBe(string.Empty);
    }

    [Fact]
    public void A_run_of_nothing_but_controls_filters_to_nothing()
    {
        TextFilter.Filter("\u0001\u0002\u000A").ShouldBeEmpty();
    }
}
