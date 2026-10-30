using Rendlio.Model;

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
        // §5: "expression = M4 (unsupported + W2502 at M1)". It must not match, because a rule that
        // matched could claim a facet or — carrying stopIfTrue — truncate the cell's candidates.
        foreach (CellValue value in EveryValueClass())
        {
            Match(Rule(CfRuleType.Expression), value).ShouldBeFalse(value.ToString());
        }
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
    [InlineData(CfRuleType.ContainsText, "§5.2")]
    [InlineData(CfRuleType.NotContainsText, "§5.2")]
    [InlineData(CfRuleType.BeginsWith, "§5.2")]
    [InlineData(CfRuleType.EndsWith, "§5.2")]
    [InlineData(CfRuleType.DuplicateValues, "§5.4")]
    [InlineData(CfRuleType.UniqueValues, "§5.4")]
    [InlineData(CfRuleType.Top10, "§5.5")]
    [InlineData(CfRuleType.AboveAverage, "§5.6")]
    public void A_rule_type_a_sibling_owns_throws_and_names_the_section(CfRuleType type, string section)
    {
        // Rather than answering false, which would be a silent "this rule never matches" — the
        // shape FS-00 §3's no-silent-approximation rule exists to prevent. Unreachable in
        // production until the §7 pipeline child wires a live conversion, because that child
        // depends on every matcher.
        NotSupportedException thrown = Should.Throw<NotSupportedException>(
            () => Match(Rule(type), new CellValue.Number(1)));

        thrown.Message.ShouldContain(section);
        thrown.Message.ShouldContain("FS-04");
    }

    [Fact]
    public void Every_one_of_FS_04_5s_eighteen_types_is_dispatched()
    {
        // The census: §5 disposes of all eighteen ST_CfType values, so every one of them must
        // either answer or name its owner. A type that fell through to the default arm would come
        // back ArgumentOutOfRangeException, which is neither.
        foreach (CfRuleType type in Enum.GetValues<CfRuleType>())
        {
            try
            {
                Match(Rule(type), new CellValue.Number(1));
            }
            catch (NotSupportedException)
            {
                // Declined, and the theory above pins which section it named.
            }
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
        Should.Throw<ArgumentNullException>(static () => Match(null!, CellValue.Blank.Instance));
        Should.Throw<ArgumentNullException>(static () => Match(Rule(CfRuleType.ContainsBlanks), null!));
        Should.Throw<ArgumentNullException>(static () => CfMatcher.Matches(
            Rule(CfRuleType.ContainsBlanks),
            CellValue.Blank.Instance,
            new CellRef(1, 1),
            null!,
            CfRun.Context));
        Should.Throw<ArgumentNullException>(static () => CfMatcher.Matches(
            Rule(CfRuleType.ContainsBlanks),
            CellValue.Blank.Instance,
            new CellRef(1, 1),
            CfSheetValues.Empty,
            null!));
        Should.Throw<ArgumentNullException>(static () => CfMatcher.IsBlank(null!));
        Should.Throw<ArgumentNullException>(static () => CfMatcher.IsError(null!));
        Should.Throw<ArgumentNullException>(static () => CfMatcher.PlainText(null!));
    }

    /// <summary>
    /// §5's dispatch at one address of an empty grid, against <see cref="CfRun.Context"/>'s
    /// reference date — everything but §5.1 ignores the address and the grid, and §5.1 has its
    /// own tests (<see cref="CfCellIsTests"/>) for the two it does not.
    /// </summary>
    private static bool Match(CfRule rule, CellValue value) =>
        CfMatcher.Matches(rule, value, new CellRef(1, 1), CfSheetValues.Empty, CfRun.Context);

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
