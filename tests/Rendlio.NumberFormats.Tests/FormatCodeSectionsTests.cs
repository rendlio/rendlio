namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §5 step 1 / §3: the section splitter. A <c>;</c> inside <c>"…"</c> or after <c>\</c> does
/// not split, and everything downstream counts sections, so a wrong split is a wrong section count
/// and a wrong selection rule.
/// </summary>
public sealed class FormatCodeSectionsTests
{
    /// <param name="code">The format code.</param>
    /// <param name="expected">The sections, joined by <c>|</c>.</param>
    [Theory]
    [InlineData("", "")]
    [InlineData("0", "0")]
    [InlineData("0.0;-0.0", "0.0|-0.0")]
    [InlineData("0;;", "0||")]
    [InlineData(";;;\"hidden\"", "|||\"hidden\"")]
    [InlineData("0;0;0;0;0", "0|0|0|0|0")]
    public void A_semicolon_outside_quotes_and_escapes_splits(string code, string expected) =>
        string.Join('|', FormatCodeSections.Split(code)).ShouldBe(expected);

    /// <param name="code">The format code.</param>
    /// <param name="expected">The sections, joined by <c>|</c>.</param>
    [Theory]
    [InlineData("\"a;b\"", "\"a;b\"")]
    [InlineData("0\"a;b\"0;0", "0\"a;b\"0|0")]
    [InlineData("0\\;0", "0\\;0")]
    [InlineData("0\\;0;1", "0\\;0|1")]
    [InlineData("\"a;b", "\"a;b")]
    [InlineData("0\\", "0\\")]
    public void A_quoted_or_escaped_semicolon_does_not(string code, string expected) =>
        string.Join('|', FormatCodeSections.Split(code)).ShouldBe(expected);

    [Fact]
    public void A_backslash_inside_a_quoted_run_is_an_ordinary_character()
    {
        // §4: no token recognition inside a quoted run, so the backslash there escapes nothing —
        // which means the following quote still closes the run and the `;` after it still splits.
        FormatCodeSections.Split("\"a\\\";0").ShouldBe(["\"a\\\"", "0"]);
    }

    [Fact]
    public void The_split_is_total_over_a_hostile_code()
    {
        // Lone surrogates, an unterminated quote and a dangling escape all at once: the splitter
        // runs to the end rather than throwing, and §5 step 6 is what rejects the result.
        string hostile = "\ud800" + "0;\"unterminated\ud800;0\\";

        List<string> sections = FormatCodeSections.Split(hostile);

        sections.Count.ShouldBe(2);
        string.Concat(sections).Length.ShouldBe(hostile.Length - 1);
    }

    [Fact]
    public void The_empty_code_is_one_empty_section()
    {
        // §3 renders an empty section as the empty string, so an empty code is a hidden value
        // rather than a code with no sections at all.
        FormatCodeSections.Split(string.Empty).ShouldBe([string.Empty]);
    }
}
