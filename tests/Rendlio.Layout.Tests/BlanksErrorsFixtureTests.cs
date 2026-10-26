using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/blanks-errors</c> — FS-04 §5.3 asserted against the committed bytes: the
/// blank test, the error test, and the two <c>not…</c> variants as exact negations.
/// </summary>
/// <remarks>
/// The fixture states all four types over one column and none of them carries <c>stopIfTrue</c>, so
/// the matched list for a cell is the answer to all four questions at once — which is what makes
/// "exact negation" a property the fixture can falsify rather than two independent assertions.
/// </remarks>
public sealed class BlanksErrorsFixtureTests
{
    /// <summary>The four rules, by the priority each states.</summary>
    private const int ContainsBlanks = 1;
    private const int NotContainsBlanks = 2;
    private const int ContainsErrors = 3;
    private const int NotContainsErrors = 4;

    [Fact]
    public void The_sheet_states_the_four_types_of_FS_04_5_3_and_nothing_else()
    {
        Run().Rules.Select(static rule => (rule.Priority, rule.Type)).ShouldBe(
        [
            (ContainsBlanks, CfRuleType.ContainsBlanks),
            (NotContainsBlanks, CfRuleType.NotContainsBlanks),
            (ContainsErrors, CfRuleType.ContainsErrors),
            (NotContainsErrors, CfRuleType.NotContainsErrors),
        ]);
    }

    [Theory]
    [InlineData("A1", "an absent cell")]
    [InlineData("A2", "an empty inline string")]
    [InlineData("A3", "one U+0020")]
    [InlineData("A4", "three U+0020")]
    public void Blank_is_an_empty_cell_or_text_of_U0020_alone(string reference, string what)
    {
        // §5.3: "cell is Blank, or is Text consisting solely of U+0020 characters (including "")".
        Run().MatchedPriorities(reference).ShouldBe([ContainsBlanks, NotContainsErrors], customMessage: what);
    }

    [Theory]
    [InlineData("A5", "U+00A0, a non-breaking space")]
    [InlineData("A6", "U+0009, a tab")]
    [InlineData("A7", "' a ' — spaces around a letter")]
    [InlineData("A8", "'a'")]
    [InlineData("A9", "the number 0")]
    [InlineData("A10", "the number 5")]
    [InlineData("A11", "FALSE")]
    [InlineData("A12", "TRUE")]
    public void Whitespace_that_is_not_U0020_and_every_other_value_class_is_not_blank(
        string reference,
        string what)
    {
        // The three that separate §5.3's rule from string.IsNullOrWhiteSpace, plus the value
        // classes that are obviously not blank and would be caught by a test written against
        // "displays as nothing" instead.
        Run().MatchedPriorities(reference).ShouldBe([NotContainsBlanks, NotContainsErrors], customMessage: what);
    }

    [Fact]
    public void The_texts_the_blank_test_turns_on_reached_the_model_as_text()
    {
        // The fixture's subject is a *Text* value that reads as blank, so a parse that folded an
        // empty or all-space inline string into CellValue.Blank would leave §5.3's second clause
        // untested here while every assertion above still passed.
        CfRunResult run = Run();

        foreach (string reference in new[] { "A2", "A3", "A4", "A5", "A6", "A7" })
        {
            ValueAt(run, reference).ShouldBeOfType<CellValue.Text>(reference);
        }

        // Escapes, not the characters: U+0020 and U+00A0 are indistinguishable in a source file,
        // and rows A3 and A5 exist because §5.3 distinguishes them.
        Text(run, "A2").ShouldBe(string.Empty);
        Text(run, "A3").ShouldBe("\u0020");
        Text(run, "A4").ShouldBe("\u0020\u0020\u0020");
        Text(run, "A5").ShouldBe("\u00A0");
        Text(run, "A6").ShouldBe("\u0009");
        Text(run, "A7").ShouldBe("\u0020a\u0020");
    }

    [Fact]
    public void Every_error_kind_FS_04_2_lists_is_matched_by_the_error_test()
    {
        // §5.3: "cell value is any Error kind". All nine of §2's kinds, each on its own row, so a
        // kind the reader mapped elsewhere shows up as one failing row rather than as a silent
        // gap in a set comparison.
        CfRunResult run = Run();

        ErrorRows(run).Select(static entry => entry.Kind).ShouldBe(
        [
            CellError.Div0,
            CellError.NA,
            CellError.Name,
            CellError.Null,
            CellError.Num,
            CellError.Ref,
            CellError.Value,
            CellError.Spill,
            CellError.Calc,
        ]);

        foreach ((string reference, CellError kind) in ErrorRows(run))
        {
            run.MatchedPriorities(reference)
                .ShouldBe([NotContainsBlanks, ContainsErrors], customMessage: kind.ToString());
        }
    }

    [Fact]
    public void An_error_cell_is_matched_by_notContainsBlanks()
    {
        // §5.3's own worked example: "the not… variants are EXACT negations (an Error cell IS
        // matched by notContainsBlanks)". The one reading a human would get wrong — an error is
        // not "content" in any everyday sense — and the reason the section spells it out.
        CfRunResult run = Run();

        run.MatchedPriorities("A13").ShouldContain(NotContainsBlanks);
        run.MatchedPriorities("A13").ShouldNotContain(ContainsBlanks);
    }

    [Fact]
    public void A_blank_cell_is_matched_by_notContainsErrors()
    {
        // The negation in the other direction, which the same sentence implies and no other
        // assertion here isolates: blank is not an error, so the exact negation matches it.
        Run().MatchedPriorities("A1").ShouldContain(NotContainsErrors);
    }

    [Fact]
    public void Exactly_one_of_each_pair_matches_every_cell_of_the_sheet()
    {
        // The property behind every row above, over all 21 cells at once: `containsBlanks` and
        // `notContainsBlanks` partition the sheet, and so do the two error rules. A matcher that
        // treated either `not…` as anything but a negation breaks this for the cell it disagrees
        // about, whether or not that cell has a row of its own.
        CfRunResult run = Run();

        for (int row = 1; row <= 21; row++)
        {
            IReadOnlyList<int> matched = run.MatchedPriorities(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"A{row}"));

            matched.Count(static priority => priority is ContainsBlanks or NotContainsBlanks)
                .ShouldBe(1, customMessage: $"row {row}: blank pair");
            matched.Count(static priority => priority is ContainsErrors or NotContainsErrors)
                .ShouldBe(1, customMessage: $"row {row}: error pair");
        }
    }

    [Fact]
    public void Evaluating_the_sheet_reports_nothing()
    {
        // Nothing in this workbook is unsupported, approximated or malformed: the four types are
        // M1 and every dxfId resolves. A warning here would mean the module had started flagging
        // content it handles.
        Run().Warnings.ShouldBeEmpty();
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.BlanksErrors);

    private static IReadOnlyList<(string Reference, CellError Kind)> ErrorRows(CfRunResult run) =>
    [
        .. Enumerable.Range(13, 9)
            .Select(row => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"A{row}"))
            .Select(reference => (
                reference,
                ValueAt(run, reference).ShouldBeOfType<CellValue.Error>(reference).Value)),
    ];

    private static CellValue ValueAt(CfRunResult run, string reference)
    {
        CellRef address = A1.Parse(reference);
        return run.Sheet.Rows
            .SelectMany(static row => row.Cells)
            .FirstOrDefault(cell => cell.Ref == address)
            ?.Value
            ?? CellValue.Blank.Instance;
    }

    private static string Text(CfRunResult run, string reference) => string.Concat(
        ValueAt(run, reference).ShouldBeOfType<CellValue.Text>(reference).Value.Runs.Select(static r => r.Text));
}
