using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/text-rules</c> — FS-04 §5.2 asserted against the committed bytes: the fold,
/// the needle's position, the cell text of every value class, the General derivation of a number,
/// and the empty needle.
/// </summary>
/// <remarks>
/// Column A states all four types and none of them carries <c>stopIfTrue</c>, so the matched list
/// for a cell is the answer to all four questions at once — which is what makes
/// "<c>notContainsText</c> is the exact negation" a property the fixture can falsify rather than two
/// assertions that happen to agree. Same shape, and the same reason, as
/// <see cref="BlanksErrorsFixtureTests"/>.
/// </remarks>
public sealed class TextRulesFixtureTests
{
    /// <summary>Column A's four rules, by the priority each states.</summary>
    private const int Contains = 1;
    private const int NotContains = 2;
    private const int Begins = 3;
    private const int Ends = 4;

    /// <summary>Column B's two rules.</summary>
    private const int Year = 10;
    private const int Decimal = 11;

    /// <summary>Column C's four rules, the empty-needle repeat of column A's.</summary>
    private const int EmptyContains = 20;
    private const int EmptyNotContains = 21;
    private const int EmptyBegins = 22;
    private const int EmptyEnds = 23;

    [Fact]
    public void The_sheet_states_the_four_types_of_FS_04_5_2_and_their_needles()
    {
        // The needles as well as the types, because three of §5.2's four questions are about the
        // needle: the fold (column A), the empty one (C), and the ABSENT one (D). Absent and empty
        // are two different values of CfRule.Text — null and "" — and a reader that folded them
        // together would leave the last four rows below reading identically to C's.
        Run().Rules.Select(static rule => (rule.Priority, rule.Type, rule.Text)).ShouldBe(
        [
            (Contains, CfRuleType.ContainsText, "AL"),
            (NotContains, CfRuleType.NotContainsText, "AL"),
            (Begins, CfRuleType.BeginsWith, "AL"),
            (Ends, CfRuleType.EndsWith, "AL"),
            (Year, CfRuleType.ContainsText, "2024"),
            (Decimal, CfRuleType.ContainsText, "4.5"),
            (EmptyContains, CfRuleType.ContainsText, ""),
            (EmptyNotContains, CfRuleType.NotContainsText, ""),
            (EmptyBegins, CfRuleType.BeginsWith, ""),
            (EmptyEnds, CfRuleType.EndsWith, ""),
            (AbsentContains, CfRuleType.ContainsText, null),
            (AbsentNotContains, CfRuleType.NotContainsText, null),
            (AbsentBegins, CfRuleType.BeginsWith, null),
            (AbsentEnds, CfRuleType.EndsWith, null),
        ]);
    }

    /// <summary>Column D's four rules, which state no <c>@text</c> at all — FS-04 OPEN-23.</summary>
    private const int AbsentContains = 30;
    private const int AbsentNotContains = 31;
    private const int AbsentBegins = 32;
    private const int AbsentEnds = 33;

    [Theory]

    // The needle whole, and the same needle in the other case — A3 differs from A2 in nothing else,
    // so it is the fold on its own.
    [InlineData("A2", "AL")]
    [InlineData("A3", "al — the fold, and nothing else")]
    public void A_cell_that_is_the_needle_matches_all_three_positive_types(string reference, string what)
    {
        Run().MatchedPriorities(reference).ShouldBe([Contains, Begins, Ends], customMessage: what);
    }

    [Theory]
    [InlineData("A4", "ALPHA — the needle at the start")]
    public void The_needle_at_the_start_begins_but_does_not_end(string reference, string what)
    {
        Run().MatchedPriorities(reference).ShouldBe([Contains, Begins], customMessage: what);
    }

    [Theory]
    [InlineData("A5", "REAL — the needle at the end")]
    public void The_needle_at_the_end_ends_but_does_not_begin(string reference, string what)
    {
        Run().MatchedPriorities(reference).ShouldBe([Contains, Ends], customMessage: what);
    }

    [Theory]
    [InlineData("A6", "hALo — the needle in the middle, mixed case")]
    [InlineData("A10", "FALSE — §5.2's Boolean row")]
    [InlineData("A12", "#VALUE! — §5.2's Error row")]
    public void The_needle_inside_the_text_only_contains(string reference, string what)
    {
        Run().MatchedPriorities(reference).ShouldBe([Contains], customMessage: what);
    }

    [Theory]
    [InlineData("A1", "an absent cell — S is \"\"")]
    [InlineData("A7", "'A L' — the near miss that keeps the comparison ordinal")]
    [InlineData("A8", "an empty inline string")]
    [InlineData("A9", "the number 12")]
    [InlineData("A11", "TRUE — the Boolean row's other half")]
    [InlineData("A13", "#DIV/0! — the Error row's other half")]
    public void A_cell_the_needle_is_absent_from_matches_notContainsText_alone(string reference, string what)
    {
        Run().MatchedPriorities(reference).ShouldBe([NotContains], customMessage: what);
    }

    [Fact]
    public void NotContainsText_matches_exactly_the_cells_containsText_does_not()
    {
        // §5.2: "notContainsText = negation". The property over all thirteen cells at once, so a
        // matcher that special-cased any one value class fails here whether or not that cell has a
        // row above.
        CfRunResult run = Run();

        foreach (string reference in Column("A", 13))
        {
            IReadOnlyList<int> matched = run.MatchedPriorities(reference);
            matched.Count(static priority => priority is Contains or NotContains)
                .ShouldBe(1, customMessage: reference);
        }
    }

    [Fact]
    public void Every_cell_that_begins_or_ends_with_the_needle_also_contains_it()
    {
        // Not a restatement: `beginsWith` and `endsWith` are their own comparisons, and one written
        // against the wrong end of the string would still satisfy every row above for some cell.
        // This is the invariant that ties the three together over the whole column.
        CfRunResult run = Run();

        foreach (string reference in Column("A", 13))
        {
            IReadOnlyList<int> matched = run.MatchedPriorities(reference);
            if (matched.Contains(Begins) || matched.Contains(Ends))
            {
                matched.ShouldContain(Contains, customMessage: reference);
            }
        }
    }

    [Theory]
    [InlineData("B1", "2024")]
    [InlineData("B2", "20241 — the needle at the start of the rendering")]
    [InlineData("B3", "12024 — the needle at the end of it")]
    [InlineData("B6", "2024.5")]
    public void A_number_whose_General_rendering_holds_the_needle_matches(string reference, string what)
    {
        Run().MatchedPriorities(reference).ShouldContain(Year, customMessage: what);
    }

    [Fact]
    public void A_number_whose_General_rendering_does_not_hold_the_needle_does_not_match()
    {
        // The control for the four above: B4 is 2023, so the needle is genuinely absent from its
        // text rather than from the derivation.
        Run().MatchedPriorities("B4").ShouldBeEmpty();
    }

    [Fact]
    public void A_date_formatted_serial_is_serialized_through_General_and_not_through_its_display()
    {
        // FS-04 Open 3's cell, and the documented fallback §5.2 states: "Number → the cached value
        // formatted with the General format". B5 holds 45292 — 1 January 2024 — under a cellXf
        // applying built-in numFmtId 14, so the cell DISPLAYS a 2024 date and its General rendering
        // is `45292`. A derivation that reached for the applied format would match; this one does
        // not, and that is the answer the FS carries until the probe replaces it.
        CfRunResult run = Run();

        run.MatchedPriorities("B5").ShouldBeEmpty();

        // Stated from the model as well, so a fixture edit that dropped the style would leave the
        // assertion above passing for the wrong reason: the cell has to still be a date-formatted
        // serial for "General, not the display" to be what it demonstrates.
        ValueAt(run, "B5").ShouldBe(new CellValue.Number(45292));

        Cell cell = run.Sheet.Rows
            .SelectMany(static row => row.Cells)
            .Single(static candidate => string.Equals(candidate.Ref.ToA1(), "B5", StringComparison.Ordinal));
        int xf = cell.XfIndex.ShouldNotBeNull();
        run.Styles.Resolve(xf).NumberFormatId.ShouldBe(ShortDateNumberFormatId);
    }

    /// <summary>FS-01 §6.3's built-in short-date id, which <c>B5</c>'s <c>cellXf</c> applies.</summary>
    private const int ShortDateNumberFormatId = 14;

    [Fact]
    public void The_decimal_separator_of_the_derivation_is_a_point()
    {
        // §5.2's "invariant locale", read off the fixture: only B6 can hold `4.5`, and only while
        // General writes a point. Under a comma-decimal culture the engine writes `2024,5` — see
        // CfCellTextTests — so this row is what would move if the derivation ever took the render
        // culture.
        CfRunResult run = Run();

        run.MatchedPriorities("B6").ShouldBe([Year, Decimal]);

        foreach (string reference in Column("B", 5))
        {
            run.MatchedPriorities(reference).ShouldNotContain(Decimal, customMessage: reference);
        }
    }

    [Theory]
    [InlineData("C1", "an absent cell — §5.2's 'including Blank'")]
    [InlineData("C2", "the text 'x'")]
    [InlineData("C3", "the number 5")]
    [InlineData("C4", "the error #N/A")]
    public void An_empty_needle_matches_every_cell_and_its_negation_matches_none(string reference, string what)
    {
        // §5.2: "empty T: contains/beginsWith/endsWith match every cell including Blank;
        // notContainsText matches none". Blank is the case the section spells, and the one an
        // implementation that short-circuited on an empty cell would get wrong.
        Run().MatchedPriorities(reference)
            .ShouldBe([EmptyContains, EmptyBegins, EmptyEnds], customMessage: what);
    }

    [Theory]
    [InlineData("D1", "an absent cell")]
    [InlineData("D2", "the text 'x'")]
    [InlineData("D3", "the number 5")]
    [InlineData("D4", "the error #N/A")]
    public void A_rule_stating_no_needle_at_all_matches_nothing(string reference, string what)
    {
        // FS-04 OPEN-23's documented fallback, against the same four values column C holds under
        // the same four types — the two blocks differ in the `@text` attribute and in nothing else.
        // Reading absent as empty would give these cells column C's answer, so the pair is what
        // makes the fallback falsifiable rather than merely stated.
        CfRunResult run = Run();

        run.MatchedPriorities(reference).ShouldBeEmpty(customMessage: what);
        run.MatchedPriorities("C" + reference[1..])
            .ShouldBe([EmptyContains, EmptyBegins, EmptyEnds], customMessage: what);
    }

    [Fact]
    public void A_rule_stating_no_needle_is_reported_unsupported_rather_than_silently_dropped()
    {
        // FS-00 §3: no silent approximation. The rule is present in the file and not applied, which
        // is FS-09 §3's `unsupported` — four rules, four occurrences — and the detail names the open
        // row so a reader of the report can find out why. That status also puts the file at FS-09
        // §4's `unsupported-content`, which is the honest verdict for content Rendlio declined.
        //
        // Asserted against the constant, as §5's other two declined arms are. The row NUMBER inside
        // it is deliberately not re-spelled here: a literal here and a literal in the constant move
        // as a pair, so a renumber missing both would leave the report citing somebody else's row
        // with this still green. `Fs04FixtureWiringTests` pins that number against FS-04 instead.
        FeatureEntry entry = Run().Feature(Features.F_CF_TextMatch, FeatureStatus.Unsupported);

        entry.Count.ShouldBe(4);
        entry.Detail.ShouldBe(CfRuleCollection.NeedleAbsentDetail);
    }

    [Fact]
    public void The_texts_the_fold_turns_on_reached_the_model_as_text()
    {
        // The fixture's subject in column A is TEXT compared against text, so a parse that folded
        // an empty inline string into CellValue.Blank, or that normalised the case on the way in,
        // would leave the fold untested while every assertion above still passed.
        CfRunResult run = Run();

        Text(run, "A2").ShouldBe("AL");
        Text(run, "A3").ShouldBe("al");
        Text(run, "A7").ShouldBe("A L");
        Text(run, "A8").ShouldBe(string.Empty);
    }

    [Fact]
    public void Evaluating_the_sheet_reports_the_ten_needled_rules_as_rendered_and_flags_no_cf_content()
    {
        // FS-09 §3: `rendered` is "faithful per the FS rule for this feature", and the occurrence
        // count is the number of RULES — the cadence §3 step 6 and W2503 already use — so ten rules
        // owe ten occurrences whatever the cell count is. Column D's four are NOT among them, which
        // is what keeps `rendered` a statement about rules this module honoured.
        //
        // Nothing here is malformed or approximated as CF content, and FS-04's table carries no
        // code for a rule stating no needle (OPEN-23), so no W2xxx of FS-04's may appear — a
        // W25xx here would mean the module had started flagging content it handles.
        //
        // The run is NOT silent, and that is FS-02 §16.3 rather than anything this fixture does:
        // the workbook's styles part names built-in numFmtId 14, whose code Excel composes from the
        // authoring machine's short-date pattern, so the style read pins one and says so. Asserted
        // by exact content rather than by count, because "the CF module flags nothing" is the claim
        // and an empty-list check can no longer carry it.
        CfRunResult run = Run();

        run.Feature(Features.F_CF_TextMatch, FeatureStatus.Rendered).Count.ShouldBe(10);
        run.Warnings.Select(static warning => warning.Code)
            .ShouldBe([Rendlio.NumberFormats.NumberFormatWarnings.BuiltInMachineComposed]);
        run.Warnings.ShouldAllBe(warning => warning.Severity == WarningSeverity.Info);
    }

    [Fact]
    public void The_file_carrying_a_needleless_rule_lands_at_FS_09_4s_unsupported_content_verdict()
    {
        // The consequence §5.2 states for OPEN-23's fallback, asserted where a caller can see it:
        // "a file carrying the shape reaches FS-09 §4's unsupported-content verdict rather than
        // being silently ignored". The feature-entry assertion above cannot show that — the ladder
        // is what turns an occurrence into an exit code, and exit 2 is the whole difference between
        // "declined and said so" and "quietly did nothing". The dup-unique fixture is the control:
        // §5.4 declines nothing and that run lands at `success`.
        ConversionResult result = Run().Report.Result;

        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void The_same_sheet_evaluates_the_same_way_twice()
    {
        // FS-00 §3 R4. §5.2's derivation compiles a program and memoises it, so "the second cell
        // took the cached compile" is a real path through this code — and a memo keyed on anything
        // that moved between runs would show up here and nowhere else.
        Describe().ShouldBe(Describe());
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.TextRules);

    /// <summary>Every cell of one column, top down.</summary>
    private static IEnumerable<string> Column(string column, int rows) =>
        Enumerable.Range(1, rows)
            .Select(row => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{column}{row}"));

    /// <summary>The whole sheet's matched sets as one string — the determinism check's subject.</summary>
    private static string Describe()
    {
        CfRunResult run = Run();
        return string.Join(
            '\n',
            Column("A", 13).Concat(Column("B", 6)).Concat(Column("C", 4)).Concat(Column("D", 4))
                .Select(reference => reference + " " + string.Join(',', run.MatchedPriorities(reference))));
    }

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
