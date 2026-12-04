using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/defined-name-today</c> — FS-04 §5.11's <b>Defined names</b> paragraph and
/// §5.1's computed operand, over the five kinds of name a CF formula can reach: a volatile clock
/// call, a sheet-scoped name shadowing a workbook-scoped one, arithmetic over a sheet-qualified
/// reference, an ordinary numeric name nothing references, and a name no formatting profile admits.
/// </summary>
/// <remarks>
/// <para><b>The seam exists and the engine behind it does not, and that is what these pin.</b> Every
/// rule here is refused at FS-11 §2.7's preflight because no engine was produced, so all four take
/// <b>W2502</b> — the computed operand included, which is §5.1's own "the code is §5.11's, not
/// W2501's" landing. The fixture's README states the three milestones in one table and
/// <see cref="The_READMEs_milestone_table_says_which_rows_are_live_and_what_each_pending_row_waits_on"/>
/// holds that table to the same shape. Nothing here is <c>Skip</c>ped.</para>
/// <para><b>`bad` is the rule that never flips.</b> `INDIRECT` is outside FS-11's formatting profile,
/// so `=A2&gt;bad` is refused at this milestone, at phase 3d and after phase 3f alike — which is what
/// separates this fixture from <c>CF/expression-gantt</c>, where W2502 reaches zero. Excel evaluates
/// it happily, and its answer is committed in `Sheet1!E2:E6` so that the disagreement is a fact
/// about the bytes rather than a claim in prose.</para>
/// </remarks>
public sealed class DefinedNameTodayFixtureTests
{
    /// <summary>The day the fixture is pinned to — `refdate`, and the `--reference-date` a run states.</summary>
    private static readonly DateOnly Reference = new(2026, 9, 11);

    /// <summary>The six names <c>xl/workbook.xml</c> declares, in ordinal order.</summary>
    private static readonly string[] Names = ["bad", "limit", "rate", "refdate", "today", "today"];

    /// <summary>The relationships namespace a <c>&lt;sheet&gt;</c> spells its <c>r:id</c> in.</summary>
    private static readonly XNamespace Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string Readme = "spec/fixtures/CF/defined-name-today/README.md";

    [Fact]
    public void Sheet1_states_the_computed_operand_and_the_two_expression_rules_in_priority_order()
    {
        // The shape first. The `cellIs` operand is the property §5.1 turns on: `limit` is not a
        // literal and not a single-cell reference, so FS-01's parse front classifies it
        // CfOperandKind.Expression and keeps its text verbatim rather than dropping it.
        CfRunResult run = Sheet1();

        run.Rules.Select(static rule => (rule.Priority, rule.Type, rule.Operator)).ShouldBe(
        [
            (1, CfRuleType.CellIs, (CfOperator?)CfOperator.GreaterThan),
            (2, CfRuleType.Expression, null),
            (3, CfRuleType.Expression, null),
        ]);

        run.Rules.Select(static rule => rule.Operands.Single().Kind).ShouldBe(
        [
            CfOperandKind.Expression,
            CfOperandKind.Expression,
            CfOperandKind.Expression,
        ]);

        run.Rules.Select(static rule => rule.Operands.Single().Str).ShouldBe(["limit", "A2=today", "A2>bad"]);
    }

    [Fact]
    public void Sheet2_states_one_rule_and_it_reads_the_name_the_sheet_scopes()
    {
        // The same formula text as Sheet1's priority-2 rule, on a sheet that scopes `today` to
        // `TODAY()+1`. Identical bytes in the rule, a different answer from the engine — which is
        // FS-11 §3.2 step 3, and which no assertion over the rule's own text could tell apart.
        CfRunResult run = Sheet2();

        run.Rules.Select(static rule => (rule.Priority, rule.Type)).ShouldBe([(1, CfRuleType.Expression)]);
        run.Rules.Single().Operands.Single().Str.ShouldBe("A2=today");
    }

    [Fact]
    public void The_relationships_part_lists_the_two_worksheets_in_the_opposite_order_to_sheets()
    {
        // The premise every other assertion in this class rests on, and the one property that makes
        // them a regression test rather than a description. `CfRun.Of` resolves a named sheet through
        // the `r:id` its `<sheet>` binds, because pairing the n-th sheet with the n-th worksheet
        // relationship — which `LayoutFixtureRun`, Rendlio.Ooxml.Tests' `WorksheetRun` and
        // Rendlio.Harness.Cli.Tests' `LayoutProbeGeometryTests.Read` all do — evaluates each sheet's
        // rules against the OTHER sheet's cells here, silently, with the sheet name in the report
        // still reading right.
        //
        // That holds only while Excel's ordering does, and re-authoring this workbook is a documented
        // operation (README §Rebuilding). A save that happened to write the relationships in sheet
        // order would leave every other guard in this class green while the thing they guard stopped
        // being guarded, and would falsify the remarks that rest on these two orders wherever they
        // stand: `CfRun`'s, `LayoutFixtureRun`'s, `WorksheetRun`'s, `LayoutProbeGeometryTests`',
        // this class's, and the fixture README's Provenance paragraph. So the disagreement is
        // asserted rather than described — here for this workbook's two orders, and in
        // `FixtureWorksheetOrderTests` for the whole set of committed fixtures that share them.
        (string Sheet, string Id)[] declared = DeclaredSheets();
        string[] worksheets = WorksheetRelationshipsInPartOrder();

        declared.ShouldBe(
        [
            (CfFixtureNames.DefinedNameTodaySheet, "rId1"),
            (CfFixtureNames.DefinedNameTodayShadowSheet, "rId2"),
        ],
            "xl/workbook.xml's <sheets>, in document order");

        worksheets.ShouldBe(
            ["rId2", "rId1"],
            "xl/_rels/workbook.xml.rels' worksheet relationships, in document order");

        // And the consequence, stated as the three remarks state it: at every index the two orders
        // name a different relationship, so a positional pairing does not merely risk the wrong part
        // on this workbook — it takes it, for both sheets.
        for (int at = 0; at < declared.Length; at++)
        {
            worksheets[at].ShouldNotBe(
                declared[at].Id,
                $"{declared[at].Sheet} is sheet {at + 1} and the {at + 1}th worksheet relationship is "
                + "not the one it binds, which is what CfRun.Of's r:id lookup is for");
        }
    }

    [Fact]
    public void The_computed_operand_is_refused_with_the_code_FS_04_assigns_it()
    {
        // **The gap this fixture's milestone table named is closed.** FS-04 §5.1's amended paragraph
        // says a computed operand the engine refuses takes W2502 — "the causes are §5.11's preflight
        // list and the code is §5.11's, not W2501's" — and it now does. The cause is the engine being
        // unavailable, which §5.11 states alone rather than after the operand, so `limit` is no
        // longer quoted: naming it "would suggest the others were fine", and with no engine none of
        // them was.
        CfRunResult run = Sheet1();

        run.Count(CfWarnings.OperandNotLiteralOrCellRef).ShouldBe(0);

        FeatureEntry entry = run.Feature(Features.F_CF_CellisExpr, FeatureStatus.Unsupported);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(CfCellIs.ExpressionOperandDetail);
        entry.Locations.ShouldBe([ReportLocation.ForCell(CfFixtureNames.DefinedNameTodaySheet, "A2:A6")]);

        // And the operand IS named once a cause belongs to it rather than to the rule — the shape
        // §5.11 spells out, reachable through an injected evaluator until an engine exists.
        CfRunResult named = CfRun.Of(
            CfFixtureNames.DefinedNameToday,
            sheetName: CfFixtureNames.DefinedNameTodaySheet,
            expressions: new CfFakeExpressionEvaluator()
                .RefusingEverything("defined name 'limit' could not be evaluated"));

        named.Warnings
            .Where(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal))
            .Select(static warning => warning.Message)
            .ShouldContain(
                "CF expression not evaluated (defined name 'limit' could not be evaluated); rule not applied");
    }

    [Fact]
    public void Each_expression_rule_is_refused_once_per_rule_on_its_own_sheet()
    {
        // §5.11's Refusal paragraph: once per rule, at collection. Two rules on Sheet1 and one on
        // Sheet2 — and the per-SHEET split matters, because a refusal counted per workbook would
        // report three here and still pass a bare total.
        //
        // Sheet1's THIRD W2502 is §5.1's, not §5.11's: the `cellIs` rule with the computed operand
        // takes the same code now, so the codes are counted per rule type rather than in one bucket.
        CfRunResult first = Sheet1();
        CfRunResult second = Sheet2();

        first.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(3);
        second.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(1);

        foreach (CfRunResult run in (CfRunResult[])[first, second])
        {
            foreach (ReportWarning warning in run.Warnings.Where(static warning =>
                string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal)))
            {
                warning.Message.ShouldBe(
                    "CF expression not evaluated ("
                    + CfUnavailableExpressionEvaluator.Reason
                    + "); rule not applied");
                warning.Location.ShouldNotBeNull().Ref.ShouldBe("A2:A6");
            }
        }

        first.Feature(Features.F_CF_Expression, FeatureStatus.Unsupported).Count.ShouldBe(2);
        second.Feature(Features.F_CF_Expression, FeatureStatus.Unsupported).Count.ShouldBe(1);
    }

    [Fact]
    public void No_cell_on_either_sheet_claims_anything()
    {
        foreach (CfRunResult run in (CfRunResult[])[Sheet1(), Sheet2()])
        {
            foreach (string at in (string[])["A2", "A3", "A4", "A5", "A6"])
            {
                run.MatchedPriorities(at).ShouldBeEmpty(at);
                run.ClaimedBy(at).ShouldBeEmpty(at);
            }
        }
    }

    [Fact]
    public void All_six_names_are_recorded_and_none_of_them_warns()
    {
        // FS-01 OPEN-18 (c), resolved 2026-11-27 under RE-1148: W1023 is scoped to the two print
        // built-ins, and this workbook has neither. All six names still fail §4.6's grammar, all six
        // are still recorded with their text retained — which is what §5.11's Defined names
        // paragraph needs from the parse front — and none of them claims to have been "ignored for
        // print". The absence is asserted because an absence is what can regress silently.
        CfRunResult run = Sheet1();

        run.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Skipped)
            .Locations.Select(static location => location.ObjectId)
            .Order(StringComparer.Ordinal)
            .ShouldBe(Names);

        run.Warnings.ShouldNotContain(static warning =>
            string.Equals(warning.Code, ParseWarnings.DefinedNameNotReferenceUnion, StringComparison.Ordinal));
    }

    [Fact]
    public void Each_helper_column_restates_the_rule_it_stands_for_and_states_Excels_own_values()
    {
        // The same open link CF/expression-gantt's helper-block guard closes, on this fixture. The
        // cached values the next test pins are Excel's verdict on THESE rules only if the helper
        // that produced them restates the rule, and until now nothing said so: the README's table
        // was prose beside the bytes, and the four columns were transcribed into the next test by
        // hand. Both sides are derived here instead.
        //
        // Read out of the container rather than off the parsed model, for the reason FS-01 §4.5
        // rule 1 gives: the front keeps the fact of a formula and drops its text at M1, so
        // `Cell.Formula.Text` is null for every cell of every fixture in this tree.
        CfRunResult first = Sheet1();
        CfRunResult second = Sheet2();
        (string Block, string Formula, string Values)[] stated = StatedHelpers();

        stated.Select(static helper => helper.Block).ShouldBe(
            ["Sheet1!C2:C6", "Sheet1!D2:D6", "Sheet1!E2:E6", "Sheet2!C2:C6"],
            Case.Sensitive,
            $"{Readme}'s helper table states one column per rule per sheet");

        // The `cellIs` rule states an OPERAND, not a condition, so its helper is the condition the
        // operator makes of it — read off the parsed rule so a re-authored workbook that moved to
        // `lessThan`, or renamed the name, reds here rather than keeping a stale helper.
        CfRule cellIs = first.Rules[0];
        cellIs.Operator.ShouldBe(CfOperator.GreaterThan);
        stated[0].Formula.ShouldBe(
            $"A2>{cellIs.Operands.Single().Str.ShouldNotBeNull()}",
            "the cellIs rule's helper states the condition `greaterThan limit` makes of A2");

        stated[1].Formula.ShouldBe(
            Substituted(first.Rules[1].Operands.Single().Str.ShouldNotBeNull(), "refdate"),
            "Sheet1's `today` is the workbook-scoped TODAY(), so its helper reads `refdate`");

        stated[2].Formula.ShouldBe(
            first.Rules[2].Operands.Single().Str.ShouldNotBeNull(),
            "`bad` is a name, not a clock, so this helper restates its rule unchanged — which is "
                + "what makes the column Excel's answer to the very formula Rendlio refuses");

        // FS-11 §3.2 step 3, in one substitution: Sheet2 states the SAME rule text as Sheet1's
        // priority-2 rule, and resolves `today` to the sheet-scoped `TODAY()+1`. That is why this
        // helper is the only one whose substitution is not `refdate`, and why the two sheets answer
        // on different rows.
        stated[3].Formula.ShouldBe(
            Substituted(second.Rules.Single().Operands.Single().Str.ShouldNotBeNull(), "refdate+1"),
            "Sheet2's `today` is the sheet-scoped TODAY()+1, so its helper carries the +1");

        // And the table is the bytes'. Each column's top cell is where the formula was entered, and
        // the part is resolved through the sheet's r:id — which on THIS workbook is the difference
        // between reading Sheet1's helpers and Sheet2's.
        foreach ((string block, string formula, string values) in stated)
        {
            CfFixtureFormulas.Formula(CfFixtureNames.DefinedNameToday, Origin(block), SheetOf(block))
                .ShouldBe(
                    formula,
                    $"{Readme} states `={formula}` at {block}");

            // The fourth column too, through the same FS-11 §2.1 cached-value front the next test
            // reads — so the README's stated values and the committed ones cannot drift apart.
            Column(
                string.Equals(SheetOf(block), CfFixtureNames.DefinedNameTodaySheet, StringComparison.Ordinal)
                    ? first
                    : second,
                Letter(block))
                .ShouldBe(Booleans(values), $"{Readme}: Excel's saved values for {block}");
        }
    }

    [Fact]
    public void The_helper_cells_are_the_expectation_and_they_are_Excels()
    {
        // The four helper columns, read out of the parsed model — the same values the engine of
        // RE-1153 phase 3f is compared against, through the same FS-11 §2.1 cached-value front. The
        // grids are stated here rather than derived because each is five cells of one rule, and the
        // arithmetic behind them is in the README: `limit` = 100, `bad` = 7, and A2:A6 are
        // 46276 (2026-09-11), 120, 80, 46277 (2026-09-12), 7.
        CfRunResult first = Sheet1();

        Column(first, "C").ShouldBe([true, true, false, true, false], "=A2>limit");
        Column(first, "D").ShouldBe([true, false, false, false, false], "=A2=refdate");

        // The one helper that is NOT an expectation: Excel's answer for `=A2>bad`, which Rendlio
        // must never reproduce because INDIRECT is outside FS-11's formatting profile. Pinned so a
        // build that started agreeing with Excel here reds a test that says why it must not.
        Column(first, "E").ShouldBe([true, true, true, true, false], "=A2>bad — Excel's answer, not Rendlio's");

        // Sheet2's rule states the same text as Sheet1's priority-2 rule and its helper reads
        // `refdate+1`, so the two answer on DIFFERENT rows — 2026-11-27 on Sheet1 and 2026-11-28 on
        // Sheet2. That difference is the whole of FS-11 §3.2 step 3's shadowing, in five cells.
        Column(Sheet2(), "C").ShouldBe([false, false, false, true, false], "=A2=refdate+1");
    }

    [Fact]
    public void No_refused_rules_dxf_is_graded_rendered_on_either_sheet()
    {
        // **The half this method recorded as measured-not-endorsed is reconciled.** It used to read
        // "the `cellIs` rule contributes one F-CF-dxf `rendered` while being refused", because
        // CfDxfReport graded a dxf by the rule's KIND and the per-rule refusals were not in that
        // predicate. They are settled before the call now: CfRuleCollection skips the rest of the
        // reporting pass for a rule the preflight refused, so a refused rule's dxf reaches the
        // grader on neither sheet — while an `expression` rule that RUNS does reach it, because §7
        // composes its dxf in the `default` arm like any other non-visual kind.
        Sheet1().HasFeature(Features.F_CF_Dxf, FeatureStatus.Rendered).ShouldBeFalse();
        Sheet2().HasFeature(Features.F_CF_Dxf, FeatureStatus.Rendered).ShouldBeFalse();
    }

    [Fact]
    public void The_READMEs_milestone_table_says_which_rows_are_live_and_what_each_pending_row_waits_on()
    {
        // The binary-probe shape of tests/Rendlio.Cli.Tests' exit-code ladder: the README's table is
        // the fixture's public statement of which expectation this build meets, and it is held
        // against the tree so the state and the reason cannot drift apart.
        string readme = LayoutRepoPaths.Doc(Readme);

        (readme.Split("**pending**", StringSplitOptions.None).Length - 1).ShouldBe(
            1,
            "phase 3d has landed the codes and the reasons, so two of the three milestone rows are "
            + "live and only the applied-rules row is pending.");

        (readme.Split("**live**", StringSplitOptions.None).Length - 1).ShouldBe(2);

        foreach (string phase in (string[])["RE-1153 phase 3d", "RE-1153 phase 3f"])
        {
            readme.ShouldContain(phase, Case.Sensitive);
        }

        // The live row states the counts this class pins, so "live" cannot be read as a promise this
        // file does not keep — and the phase-3f row states the one refusal that never goes away,
        // which is this fixture's whole difference from CF/expression-gantt. W2501 is not among them
        // any more: every refusal on this workbook is a preflight's now, which is what phase 3d did
        // to the `cellIs` operand.
        readme.ShouldContain("W2502 ×3", Case.Sensitive);
        readme.ShouldContain("W2502 ×1", Case.Sensitive);
        readme.ShouldContain("stays refused", Case.Sensitive);

        // And the table no longer promises a W2501 count, because no rule here draws one: W2501's
        // subject has narrowed to §4's Open 44 fallback and §1's unread x14 content.
        readme.ShouldNotContain("W2501 ×", Case.Sensitive);
    }

    /// <summary>The <c>&lt;sheets&gt;</c> element of the committed package, in document order.</summary>
    /// <returns>Each sheet's name and the <c>r:id</c> it binds.</returns>
    private static (string Sheet, string Id)[] DeclaredSheets() =>
    [
        .. Part("xl/workbook.xml")
            .Descendants()
            .Where(static element => element.Name.LocalName == "sheet")
            .Select(static element => (
                Sheet: (string?)element.Attribute("name") ?? string.Empty,
                Id: (string?)element.Attribute(Relationships + "id") ?? string.Empty)),
    ];

    /// <summary>The worksheet relationships of the workbook part's own rels, in document order.</summary>
    /// <returns>Their ids.</returns>
    private static string[] WorksheetRelationshipsInPartOrder() =>
    [
        .. Part("xl/_rels/workbook.xml.rels")
            .Elements()
            .Where(static element => element.Name.LocalName == "Relationship"
                && ((string?)element.Attribute("Type"))?.EndsWith("/worksheet", StringComparison.Ordinal) is true)
            .Select(static element => (string?)element.Attribute("Id"))
            .OfType<string>(),
    ];

    /// <summary>One part of the committed package, parsed.</summary>
    /// <param name="name">The part name.</param>
    /// <returns>Its root element.</returns>
    /// <remarks>
    /// Read out of the container rather than through the parse front deliberately: the subject is the
    /// <em>order</em> two parts state their entries in, and FS-01 §2's role-located graph is under no
    /// obligation to preserve it — which is exactly why the engine is indifferent to that order and a
    /// positional test helper is not.
    /// </remarks>
    private static XElement Part(string name)
    {
        byte[] container = File.ReadAllBytes(LayoutRepoPaths.FixtureInput(CfFixtureNames.DefinedNameToday));
        using var bytes = new MemoryStream(container, writable: false);
        using var archive = new ZipArchive(bytes, ZipArchiveMode.Read);

        ZipArchiveEntry entry = archive.GetEntry(name)
            ?? throw new InvalidOperationException($"the fixture carries no {name}");

        using Stream content = entry.Open();
        return XElement.Load(content);
    }

    /// <summary>The README's helper table — each column's range, its formula and Excel's values.</summary>
    /// <returns>The rows, in the order the table states them.</returns>
    /// <remarks>
    /// The table sits inside a numbered list item, so its rows are indented; the pipes identify
    /// them and the indentation is trimmed before the row is split. The third column — what each
    /// helper stands for — is prose about the substitution rather than a value, and the assertions
    /// apply that substitution instead of parsing it.
    /// </remarks>
    private static (string Block, string Formula, string Values)[] StatedHelpers()
    {
        string[] lines = LayoutRepoPaths.Doc(Readme).Split('\n');

        int header = Array.FindIndex(
            lines,
            static line => line.Trim().StartsWith("| block | formula at its top-left |", StringComparison.Ordinal));
        header.ShouldBeGreaterThanOrEqualTo(0, $"{Readme} states no helper table");

        List<(string Block, string Formula, string Values)> helpers = [];
        for (int at = header + 2; at < lines.Length && lines[at].Trim().StartsWith('|'); at++)
        {
            string[] cells =
            [
                .. lines[at].Trim().Trim('|').Split('|', StringSplitOptions.TrimEntries),
            ];

            cells.Length.ShouldBe(4, $"{Readme}: helper row '{lines[at].Trim()}'");
            helpers.Add((Bare(cells[0]), Bare(cells[1]).TrimStart('='), Bare(cells[3])));
        }

        return [.. helpers];
    }

    /// <summary>A rule's formula as its helper states it — the substitution the README documents.</summary>
    /// <param name="rule">The rule formula, as the workbook stores it.</param>
    /// <param name="pinned">What `today` resolves to on that sheet, written as a helper can read it.</param>
    /// <returns>The helper's text.</returns>
    private static string Substituted(string rule, string pinned) =>
        rule.Replace("today", pinned, StringComparison.Ordinal);

    /// <summary>The sheet a <c>Sheet!A1:A2</c> block names.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The sheet name.</returns>
    private static string SheetOf(string block) => block.Split('!')[0];

    /// <summary>The top-left cell of a <c>Sheet!A1:A2</c> block.</summary>
    /// <param name="block">The block.</param>
    /// <returns>Its A1 address, unqualified.</returns>
    private static string Origin(string block) => block.Split('!')[1].Split(':')[0];

    /// <summary>The column letter of a one-column block.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The letter.</returns>
    private static string Letter(string block) =>
        new([.. Origin(block).TakeWhile(char.IsAsciiLetterUpper)]);

    /// <summary>A markdown cell's text, without the code fencing the README writes it in.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>Its bare text.</returns>
    private static string Bare(string cell) => cell.Trim().Trim('`');

    /// <summary>One README row's saved values, as the booleans they are.</summary>
    /// <param name="values">e.g. <c>TRUE TRUE FALSE TRUE FALSE</c>.</param>
    /// <returns>The values.</returns>
    /// <remarks>
    /// Only the two literals Excel writes are accepted: anything else throws rather than reading
    /// as <see langword="false"/>, so a typo in the table cannot quietly weaken the comparison.
    /// </remarks>
    private static bool[] Booleans(string values) =>
    [
        .. values.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static value => value switch
        {
            "TRUE" => true,
            "FALSE" => false,
            _ => throw new FormatException($"'{value}' is not one of Excel's TRUE/FALSE"),
        }),
    ];

    /// <summary>One helper column's five cached values, rows 2 to 6.</summary>
    /// <param name="run">The parsed sheet.</param>
    /// <param name="column">The column letter.</param>
    /// <returns>What Excel computed there.</returns>
    private static bool[] Column(CfRunResult run, string column) =>
    [
        .. Enumerable.Range(2, 5).Select(row =>
        {
            CellRef at = A1.Parse(column + row.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Row line = run.Sheet.Rows.Single(candidate => candidate.Index1 == at.Row1);
            Cell cell = line.Cells.Single(candidate => candidate.Ref.Col1 == at.Col1);
            return cell.Value.ShouldBeOfType<CellValue.Boolean>().Value;
        }),
    ];

    private static CfRunResult Sheet1() => Run(CfFixtureNames.DefinedNameTodaySheet);

    private static CfRunResult Sheet2() => Run(CfFixtureNames.DefinedNameTodayShadowSheet);

    /// <summary>One sheet of the fixture, evaluated at the reference date the workbook is pinned to.</summary>
    /// <param name="sheetName">The sheet.</param>
    /// <returns>The outcome.</returns>
    /// <remarks>
    /// By NAME, because Excel does not write <c>xl/_rels/workbook.xml.rels</c> in sheet order — see
    /// <c>CfRun</c>'s own remarks, which this fixture is the measurement behind.
    /// </remarks>
    private static CfRunResult Run(string sheetName) => CfRun.Of(
        CfFixtureNames.DefinedNameToday,
        referenceDate: Reference,
        sheetName: sheetName);
}
