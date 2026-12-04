using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="CfMatcher"/> — FS-04 §5's dispatch at the unit the fixtures cannot reach: the value
/// classes no workbook can carry into a cell, and the rule types this child declines.
/// </summary>
public sealed class CfMatcherTests
{
    [Fact]
    public void An_absent_value_and_an_all_space_text_are_blank_and_nothing_else_is()
    {
        // §5.3, at the unit: the blank test turns on U+0020 alone, so every other space-like
        // character the Unicode space category holds is *not* blank. string.IsNullOrWhiteSpace
        // would call all six of the second group blank, which is the substitution this rules out.
        foreach (CellValue blank in new CellValue[]
        {
            CellValue.Blank.Instance,
            Text(string.Empty),
            Text(" "),
            Text("     "),
        })
        {
            CfMatcher.IsBlank(blank).ShouldBeTrue(blank.ToString());
        }

        foreach (CellValue filled in new CellValue[]
        {
            // Escapes throughout: these characters are invisible or indistinguishable in a source
            // file, and each one is here precisely because it is NOT U+0020.
            Text("\u00A0"),
            Text("\u0009"),
            Text("\u000A"),
            Text("\u2007"),
            Text("\u3000"),
            Text("\u200B"),
            Text(" a "),
            new CellValue.Number(0),
            new CellValue.Boolean(false),
            new CellValue.Error(CellError.NA),
        })
        {
            CfMatcher.IsBlank(filled).ShouldBeFalse(filled.ToString());
        }
    }

    [Fact]
    public void A_text_spread_over_several_runs_is_blank_only_when_every_run_is()
    {
        // A rich-text cell is a list of runs (FS-01 §5), so the blank test has to read the whole
        // string rather than the first run — three runs of spaces are blank and three runs where
        // the last holds a letter are not.
        CfMatcher.IsBlank(Runs(" ", "  ", " ")).ShouldBeTrue();
        CfMatcher.IsBlank(Runs(" ", "  ", "x")).ShouldBeFalse();
        CfMatcher.IsBlank(Runs("x", " ", " ")).ShouldBeFalse();
    }

    [Fact]
    public void Every_error_kind_including_the_unknown_one_is_an_error()
    {
        // §5.3: "any Error kind". FS-01 §4.3 carries fifteen, five more than FS-04 §2's list and
        // one of them — Unknown — holding a literal the file wrote. A matcher keyed on §2's nine
        // would answer false for six kinds a workbook can genuinely contain.
        foreach (CellError kind in Enum.GetValues<CellError>())
        {
            CellValue value = kind == CellError.Unknown
                ? new CellValue.Error(kind, "#WHAT!")
                : new CellValue.Error(kind);

            CfMatcher.IsError(value).ShouldBeTrue(kind.ToString());
            CfMatcher.IsBlank(value).ShouldBeFalse(kind.ToString());
        }
    }

    [Theory]
    [InlineData(CfRuleType.ContainsBlanks, CfRuleType.NotContainsBlanks)]
    [InlineData(CfRuleType.ContainsErrors, CfRuleType.NotContainsErrors)]
    public void The_not_variants_are_exact_negations_over_every_value_class(
        CfRuleType positive,
        CfRuleType negative)
    {
        // §5.3: "not… variants are EXACT negations". Asserted as the property rather than case by
        // case, so a matcher that special-cased any one class — the error cell §5.3 calls out, or
        // a boolean, or a zero — fails here whatever the case is.
        foreach (CellValue value in EveryValueClass())
        {
            Match(Rule(positive), value)
                .ShouldBe(!Match(Rule(negative), value), value.ToString());
        }
    }

    [Fact]
    public void An_expression_rule_matches_nothing()
    {
        // §5.11: a rule the preflight refuses is "not applied", and with no evaluator integrated in
        // this build that is every expression rule. It must not match, because a rule that matched
        // could claim a facet or — carrying stopIfTrue — truncate the cell's candidates.
        foreach (CellValue value in EveryValueClass())
        {
            Match(Rule(CfRuleType.Expression), value).ShouldBeFalse(value.ToString());
        }
    }

    [Theory]
    [InlineData(CfRuleType.ContainsText)]
    [InlineData(CfRuleType.BeginsWith)]
    [InlineData(CfRuleType.EndsWith)]
    public void An_empty_needle_matches_every_cell_including_Blank(CfRuleType type)
    {
        // §5.2: "empty T: contains/beginsWith/endsWith match every cell including Blank". Blank is
        // the case worth stating — its S is "", so the sentence is only true if the three
        // comparisons are made rather than short-circuited on an empty cell.
        foreach (CellValue value in EveryValueClass())
        {
            Match(Compiled(type, needle: string.Empty), value)
                .ShouldBeTrue(value.ToString());
        }
    }

    [Fact]
    public void An_empty_needle_leaves_notContainsText_matching_none()
    {
        // The other half of the same sentence, and the one a negation implemented as anything but
        // `!contains` gets wrong.
        foreach (CellValue value in EveryValueClass())
        {
            Match(Compiled(CfRuleType.NotContainsText, needle: string.Empty), value)
                .ShouldBeFalse(value.ToString());
        }
    }

    [Theory]
    [InlineData(CfRuleType.ContainsText)]
    [InlineData(CfRuleType.NotContainsText)]
    [InlineData(CfRuleType.BeginsWith)]
    [InlineData(CfRuleType.EndsWith)]
    public void A_text_rule_stating_no_needle_at_all_is_not_applied(CfRuleType type)
    {
        // FS-04 OPEN-23's documented fallback. `@text` is optional in ECMA-376's CT_CfRule, so
        // CfRule.Text can be null, and §5.2 says only what an EMPTY needle does — which is the
        // opposite answer on every cell, since an empty needle matches all of them. All four types
        // answer false, `notContainsText` included: the rule is not applied, which is not the same
        // as its negation firing.
        foreach (CellValue value in EveryValueClass())
        {
            Match(Compiled(type, needle: null), value).ShouldBeFalse(value.ToString());
        }
    }

    [Fact]
    public void The_text_comparison_is_folded_and_ordinal_on_both_sides()
    {
        // §5.2: "both S and T are Unicode-simple-case-folded; containsText = S contains T
        // (ordinal)". Asserted at the unit because the fixture's needle is upper-case throughout,
        // so a fold applied to one side only would still pass there.
        CellValue lower = Text("half a loaf");

        Match(Compiled(CfRuleType.ContainsText, "A LOAF"), lower).ShouldBeTrue();
        Match(Compiled(CfRuleType.BeginsWith, "HALF"), lower).ShouldBeTrue();
        Match(Compiled(CfRuleType.EndsWith, "LOAF"), lower).ShouldBeTrue();
        Match(Compiled(CfRuleType.ContainsText, "halfa"), lower).ShouldBeFalse();
    }

    [Theory]
    [MemberData(
        nameof(CfTextFoldTests.DivergesFromSimpleFolding),
        MemberType = typeof(CfTextFoldTests))]
    public void A_text_rule_folds_through_the_shared_helper_where_it_diverges(
        string symbol,
        string letter,
        string name)
    {
        // "Both S and T are folded with the shared CfTextFold" — asserted AGAINST that helper
        // rather than against a literal, which is what keeps the two from drifting. A matcher that
        // spelt a StringComparison of its own would answer exactly this today and would stop
        // tracking the helper the day FS-04 OPEN-12 is settled with a real folding table. The
        // needle sits at both ends of the cell text, so all four types have something to say.
        string cell = symbol + "x" + symbol;

        foreach ((CfRuleType type, bool expected) in new[]
        {
            (CfRuleType.ContainsText, CfTextFold.Contains(cell, letter)),
            (CfRuleType.NotContainsText, !CfTextFold.Contains(cell, letter)),
            (CfRuleType.BeginsWith, CfTextFold.StartsWith(cell, letter)),
            (CfRuleType.EndsWith, CfTextFold.EndsWith(cell, letter)),
        })
        {
            Match(Compiled(type, letter), Text(cell))
                .ShouldBe(expected, $"{name} / {type}");
        }
    }

    [Theory]

    // The pairs §5.1 names and OPEN-12 records as AGREEING with simple case folding: the three
    // sigmas, the Turkish dotless i, ß against ss, and an ordinary accented letter.
    [InlineData("Σίσυφος", "σ", true)]
    [InlineData("ςίσυφος", "Σ", true)]
    [InlineData("ırmak", "i", false)]
    [InlineData("Straße", "STRAßE", true)]
    [InlineData("Straße", "STRASSE", false)]
    [InlineData("café", "É", true)]
    public void A_text_rule_folds_through_the_shared_helper_where_it_agrees(
        string cell,
        string needle,
        bool matches)
    {
        // Both halves in one assertion: the literal answer, so the row is falsifiable on its own,
        // and the helper's answer beside it, so §5.2 and §5.1 cannot come to disagree about the
        // same pair. `Straße`/`STRAßE` is the row an ordinal comparison gets wrong and
        // `Straße`/`STRASSE` the row a FULL fold would get wrong — §5.2 asks for neither.
        CfTextFold.Contains(cell, needle).ShouldBe(matches, "the shared helper");

        Match(Compiled(CfRuleType.ContainsText, needle), Text(cell))
            .ShouldBe(matches);
        Match(Compiled(CfRuleType.NotContainsText, needle), Text(cell))
            .ShouldBe(!matches);
    }

    [Theory]
    [InlineData(CfRuleType.DuplicateValues)]
    [InlineData(CfRuleType.UniqueValues)]
    public void A_duplicate_rule_reaching_the_matcher_with_no_key_index_says_so(CfRuleType type)
    {
        // The collector builds an index for exactly these two types and the matcher dispatches on
        // exactly these two types, so the two decisions are one test written twice. Answering
        // "count 0" instead would make a wiring mistake read as "nothing is a duplicate" — a whole
        // rule silently not applying, which is what FS-00 §3 forbids being silent about.
        Should.Throw<InvalidOperationException>(
                () => Match(Compiled(type), new CellValue.Number(1)))
            .Message.ShouldContain("§5.4");
    }

    [Theory]
    [InlineData(CfRuleType.ColorScale)]
    [InlineData(CfRuleType.DataBar)]
    [InlineData(CfRuleType.IconSet)]
    public void The_three_visual_kinds_apply_to_numeric_cells_only(CfRuleType type)
    {
        // §5.8 "only numeric cells receive a fill", §5.10 "non-numeric cells get no icon", and
        // §5.9's u(v), which is defined over a number. That predicate is all §3 steps 4 and 5 need;
        // the maths after it belongs to those sections' own children.
        foreach (CellValue value in EveryValueClass())
        {
            Match(Rule(type), value).ShouldBe(value is CellValue.Number, value.ToString());
        }
    }

    [Theory]
    [InlineData(CfRuleType.Top10)]
    [InlineData(CfRuleType.AboveAverage)]
    public void The_two_statistics_types_apply_to_numeric_cells_only(CfRuleType type)
    {
        // §5.5 and §5.6 each close on "Non-numeric cells never match". Over the empty domain these
        // rules state, §5.5 has no k-th element and §5.6 no mean, so every class answers false —
        // which is the half this dispatch can see. Which numeric cells match is CfTop10Tests' and
        // CfAboveAverageTests', over a domain that holds something.
        foreach (CellValue value in EveryValueClass())
        {
            Match(Rule(type) with { Rank = 1 }, value).ShouldBeFalse(value.ToString());
        }
    }

    [Fact]
    public void Every_one_of_FS_04_5s_eighteen_types_is_dispatched()
    {
        // The census: §5 disposes of all eighteen ST_CfType values and every one of them now
        // answers here. A type that fell through to the default arm would come back
        // ArgumentOutOfRangeException, which is not an answer.
        foreach (CfRuleType type in Enum.GetValues<CfRuleType>())
        {
            Match(Compiled(type, needle: string.Empty, EmptyScope), new CellValue.Number(1));
        }

        Enum.GetValues<CfRuleType>().Length.ShouldBe(18);
    }

    [Fact]
    public void A_cellIs_rule_FS_04_5_1_cannot_evaluate_matches_nothing()
    {
        // FS-04 Open 16's documented fallback, from the dispatch's own side: Rule() states no
        // @operator, which §5.1 pairs every operand count against, so the rule is not applied —
        // no match, and therefore no claim and no stopIfTrue truncation. The refusal is reported
        // once per rule by CfRuleCollection, not here (CfRuleCollection reports it as
        // F-CF-cellis unsupported).
        foreach (CellValue value in EveryValueClass())
        {
            Match(Rule(CfRuleType.CellIs), value).ShouldBeFalse(value.ToString());
        }
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        Should.Throw<ArgumentNullException>(static () =>
            Match((CfCompiledRule)null!, CellValue.Blank.Instance));
        Should.Throw<ArgumentNullException>(static () => Match(Rule(CfRuleType.ContainsBlanks), null!));

        // The sheet's grid (§5.1) and the run's reference date (§5.7) were two required parameters
        // of their own before §5.2 folded the per-sheet services into CfMatchContext. They are now
        // members of one required record, so "the grid is missing" is not a call this signature
        // admits: the record's own constructor takes all three positionally. What survives of both
        // guards is this — the context itself is required.
        Should.Throw<ArgumentNullException>(static () => CfMatcher.Matches(
            Compiled(CfRuleType.ContainsBlanks),
            CellValue.Blank.Instance,
            new CellRef(1, 1),
            null!));

        // And where a member genuinely can go missing — a context built by hand around a null — the
        // section that reads it still refuses rather than treating it as an empty grid. That is
        // §5.1's own guard, at the place the merge moved it to.
        Should.Throw<ArgumentNullException>(static () => CfMatcher.Matches(
            Compiled(CfRuleType.CellIs),
            CellValue.Blank.Instance,
            new CellRef(1, 1),
            new CfMatchContext(null!, CellText, CfRun.Context, new ReportBuilder(CfRun.Messages), "s")));
        Should.Throw<ArgumentNullException>(static () => CfMatcher.IsBlank(null!));
        Should.Throw<ArgumentNullException>(static () => CfMatcher.IsError(null!));
        Should.Throw<ArgumentNullException>(static () => CfMatcher.PlainText(null!));
    }

    /// <summary>
    /// §5's dispatch at one address of an empty grid, with §5.2's cell-text derivation and against
    /// <see cref="CfRun.Context"/>'s reference date — everything but §5.1 ignores the address and
    /// the grid, and §5.1 has its own tests (<see cref="CfCellIsTests"/>) for the two it does not.
    /// </summary>
    private static bool Match(CfCompiledRule rule, CellValue value) =>
        CfMatcher.Matches(
            rule,
            value,
            new CellRef(1, 1),
            new CfMatchContext(CfSheetValues.Empty, CellText, CfRun.Context, new ReportBuilder(CfRun.Messages), "s"));

    /// <summary>The same, for a rule no §5 section needs collector-side precomputation for.</summary>
    private static bool Match(CfRule rule, CellValue value) =>
        Match(
            new CfCompiledRule(
                rule,
                Dxf: null,
                Duplicates: null,
                Refused: false,
                NoStatistics(),
                Scale: null,
                new CfPreparedRule()),
            value);

    /// <summary>
    /// The §7 slot for a rule handed straight to the matcher. No section exercised here reads a
    /// statistic, so it is never forced, and these rules state no range, so it is empty.
    /// </summary>
    private static Lazy<CfRangeStatistics> NoStatistics() =>
        new(() => CfSheet.Over(CfSheet.Of()));

    /// <summary>One value of every class FS-01 §4.3 admits, plus the edges §5.3 turns on.</summary>
    private static IEnumerable<CellValue> EveryValueClass() =>
    [
        CellValue.Blank.Instance,
        Text(string.Empty),
        Text("  "),
        Text("\u00A0"),
        Text("x"),
        new CellValue.Number(0),
        new CellValue.Number(-1.5),
        new CellValue.Boolean(true),
        new CellValue.Boolean(false),
        new CellValue.Error(CellError.Div0),
        new CellValue.Error(CellError.NA),
        new CellValue.Error(CellError.Unknown, "#WHAT!"),
    ];

    private static CellValue.Text Text(string text) => new(RichText.Plain(text));

    private static CellValue.Text Runs(params string[] runs) =>
        new(new RichText([.. runs.Select(static run => new RichRun(run, null))]));

    /// <summary>§5.2's cell-text derivation, shared by every case here — it holds no per-sheet state.</summary>
    private static readonly CfCellText CellText = new();

    /// <summary>
    /// A §5.4 key index over an empty scope, for the census alone: every count is zero, so both
    /// duplicate types answer false and neither throws.
    /// </summary>
    private static readonly CfDuplicateKeys EmptyScope =
        new(CfRun.Of(CfFixtureNames.DupUnique).Sheet, []);

    /// <summary>One rule as the collector would hand it to the matcher.</summary>
    /// <param name="type">The rule type.</param>
    /// <param name="needle">Its <c>@text</c>; null is the absent attribute OPEN-23 is about.</param>
    /// <param name="duplicates">§5.4's key index, for the two types that read one.</param>
    /// <returns>The compiled rule.</returns>
    private static CfCompiledRule Compiled(
        CfRuleType type,
        string? needle = null,
        CfDuplicateKeys? duplicates = null) => new(
            Rule(type) with { Text = needle },
            Dxf: null,
            duplicates,
            Refused: false,
            NoStatistics(),
            Scale: null,
            new CfPreparedRule());

    private static CfRule Rule(CfRuleType type) => new(
        Priority: 1,
        Type: type,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: true,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: null,
        TwinId: null);
}
