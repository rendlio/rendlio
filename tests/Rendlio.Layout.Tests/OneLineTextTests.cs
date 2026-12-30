using Rendlio.Model;
using Rendlio.NumberFormats;
using CellValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>How much of a text on one line is printed: Excel's own answers (16.0.20625, FS-03 §8.8).</summary>
public sealed class OneLineTextTests
{
    private static readonly RunProperties Bold = new(null, null, true, null, null, null, null, null, null);

    [Fact]
    public void A_text_of_1024_characters_is_printed_whole_and_a_longer_one_is_not()
    {
        var whole = RichText.Plain(new string('x', 1024));
        (CellValue value, CellDisplay display) = OneLineText.Of(new CellValue.Text(whole), Shown(whole));

        ((CellValue.Text)value).Value.ShouldBeSameAs(whole);
        display.Segments.ShouldBe([new OutText(new string('x', 1024))]);

        Printed(RichText.Plain(new string('x', 1025))).ShouldBe([1024]);
    }

    [Fact]
    public void A_run_with_a_format_of_its_own_has_1024_characters_for_itself()
    {
        Printed(new RichText([Run(1500, null), Run(1500, Bold)])).ShouldBe([1024, 1024]);
        Printed(new RichText([Run(1500, Bold), Run(1500, Bold)])).ShouldBe([1024, 1024], "two that look the same are two");
        Printed(new RichText([Run(600, null), Run(600, Bold), Run(1800, null)])).ShouldBe([600, 600, 1024]);
    }

    [Fact]
    public void Runs_without_a_format_of_their_own_count_as_one_text() =>
        Printed(new RichText([Run(500, null), Run(800, null), Run(1700, null)])).ShouldBe([500, 524, 0]);

    [Fact]
    public void A_character_of_two_units_counts_as_two_and_is_not_divided()
    {
        string letters = string.Concat(Enumerable.Repeat("\U0001D54F", 1500));

        Printed(RichText.Plain(letters)).ShouldBe([1024]);
        Printed(new RichText([new RichRun("x" + letters, null), Run(5, null)])).ShouldBe([1023, 0]);
    }

    [Fact]
    public void A_text_its_format_adds_something_to_is_cut_as_it_is_shown()
    {
        var value = new CellValue.Text(RichText.Plain(new string('x', 3000)));
        CellDisplay display = Shown(value.Value) with { Segments = [new OutText("- " + new string('x', 3000)), new OutSkip('_')] };

        (CellValue same, CellDisplay cut) = OneLineText.Of(value, display);

        same.ShouldBeSameAs(value);
        cut.Segments.ShouldBe([new OutText("- " + new string('x', 1022)), new OutSkip('_')]);
    }

    private static RichRun Run(int length, RunProperties? props) => new(new string('x', length), props);

    private static CellDisplay Shown(RichText text) =>
        new([new OutText(string.Concat(text.Runs.Select(static run => run.Text)))], null, ValueClass.Text, NumericHashEligible: false);

    /// <summary>How many characters of each run are printed; what is shown is the same text.</summary>
    private static int[] Printed(RichText text)
    {
        (CellValue value, CellDisplay display) = OneLineText.Of(new CellValue.Text(text), Shown(text));

        RichText printed = ((CellValue.Text)value).Value;
        display.Segments.ShouldBe(Shown(printed).Segments);
        return [.. printed.Runs.Select(static run => run.Text.Length)];
    }
}
