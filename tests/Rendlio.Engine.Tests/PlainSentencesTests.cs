namespace Rendlio.Engine.Tests;

/// <summary>
/// No sentence that a user reads names one of our papers or milestones. <see cref="DiagnoseConvertRungTests"/>
/// asks it of the report of every committed workbook; here of the sentences that no workbook reaches.
/// </summary>
public sealed class PlainSentencesTests
{
    [Fact]
    public void No_warning_names_a_paper() =>
        EngineWarnings.Messages.Definitions
            .Where(static definition => PlainSentences.Paper().IsMatch(definition.Template))
            .ShouldBeEmpty();

    [Fact]
    public void No_constant_sentence_of_the_engine_names_a_paper()
    {
        (string Name, string Text)[] constants = [.. PlainSentences.Constants()];

        constants.Length.ShouldBeGreaterThan(500, "the details of the reports are among them");
        constants.Where(static constant => PlainSentences.Paper().IsMatch(constant.Text))
            .Select(static constant => constant.Name)
            .ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not drawn (FS-05 §3.4)")]
    [InlineData("not drawn until M4")]
    [InlineData("not measured yet (OPEN-38)")]
    [InlineData("no rule was found (Open 17)")]
    public void A_sentence_that_names_one_is_found(string sentence) =>
        PlainSentences.Paper().IsMatch(sentence).ShouldBeTrue();
}
