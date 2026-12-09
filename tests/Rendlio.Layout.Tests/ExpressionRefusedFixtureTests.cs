using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/expression-refused</c> — FS-04 §5.11's Refusal paragraph: "a rule this front
/// cannot evaluate is not applied, counts one <c>unsupported</c> occurrence against
/// <c>F-CF-expression</c>, and raises W2502 once … the causes are FS-11's per-rule preflight, and
/// <c>{reason}</c> names the one that fired".
/// </summary>
/// <remarks>
/// <para><b>The fixture's subject is that the refusal is per rule.</b> FS-11 §3.3 step 3 refuses a
/// <em>workbook</em> whose closure holds one violation — "REFUSE recalculation entirely" — and
/// §5.11 refuses a <em>rule</em>. Twelve causes, each on its own row so the report's locations tell
/// them apart, under two rules that cover every one of those rows: an <c>expression</c> rule whose
/// condition states nothing on §3.3's list, and a <c>notContainsBlanks</c> control that is not an
/// <c>expression</c> rule at all.</para>
/// <para><b>Guard style: these assertions are today's behaviour, and they name the two phases that
/// move them.</b> The runs below compose no evaluator at all, so §5.11's preflight refuses on its
/// first listed cause for every rule and one <c>{reason}</c> covers all thirteen. Two later phases
/// of this programme move that, and each moves a different half:</para>
/// <list type="bullet">
/// <item><description><b>Phase 3d</b>, the layout child, brings the per-rule preflight in. The
/// refusal count does not move — at 3d's merge point the runs these counts are taken from compose
/// no evaluator, so every rule still refuses, the evaluable one included — but each
/// <c>{reason}</c> becomes that rule's own cause. Phase 3e has since certified the profile's
/// <c>formatting</c> scope, and the count still does not move: those runs pass no
/// <c>ICfExpressionEvaluator</c> to <c>CfRun.Of</c>, so <c>CfEvaluator</c> takes
/// <c>CfUnavailableExpressionEvaluator</c> and FS-11 §2.7 (g) case 1 refuses every rule whatever
/// the profile promises — a built shim would not change it, since nothing this assembly reaches
/// probes for a library.
/// <see cref="The_report_cannot_yet_tell_the_twelve_causes_apart"/> is what reddens on it.</description></item>
/// <item><description><b>Phase 3f</b>, the programme acceptance that joins the adapter and the
/// certified profile, is where the evaluable rule at
/// <see cref="EvaluablePriority"/> renders and drops out of the refusal count.
/// <see cref="The_evaluable_rule_is_refused_at_this_milestone_too"/> is what reddens on
/// it.</description></item>
/// </list>
/// <para><b>Two workbooks, one table.</b> Four of the twelve causes are shapes desktop Excel will
/// not load, and <c>spec/excel-verdicts.json</c> asks its question per workbook — so those four sit
/// in <see cref="CfFixtureNames.ExpressionRefusedExcelRefusedFile"/>, declared
/// <c>refuses-by-design</c>, and the other eight sit in an <c>input.xlsx</c> that opens. Each cause
/// keeps the row and the priority it has in the table below whichever file it is in, so
/// <see cref="Every_cause_sits_on_its_own_row_in_exactly_one_of_the_two_workbooks"/> can read the
/// two files as one fixture.</para>
/// </remarks>
public sealed class ExpressionRefusedFixtureTests
{
    /// <summary>
    /// One cause on FS-11 §3.3's preflight list, as the fixture states it.
    /// </summary>
    /// <param name="Row">
    /// The row the rule covers, which is also its <c>@priority</c>: the cause's 1-based position in
    /// FS-11 §3.3's order.
    /// </param>
    /// <param name="Key">The cause's short name — the key the fixture's README tables on.</param>
    /// <param name="Formula">
    /// The <c>cfRule/formula</c> text, or <see langword="null"/> for the three §3.2 structural
    /// causes, whose formulas are thousands of characters of repetition and are held to the limit
    /// they pass rather than to a copy of themselves
    /// (<see cref="Each_structural_cause_is_one_past_the_FS_11_limit_it_names"/>).
    /// </param>
    private sealed record Cause(int Row, string Key, string? Formula);

    /// <summary>
    /// The twelve causes, in FS-11 §3.3's order: the profile check, §3.4's excluded-by-design
    /// categories, the five unconditional violations, then §3.2's three structural caps.
    /// </summary>
    /// <remarks>
    /// Restated here rather than shared with the generator, which is <c>internal</c> to its own
    /// assembly — the same arrangement, and the same reason, as
    /// <see cref="CfFixtureNames.TimePeriodReference"/>. What holds the two copies together is the
    /// committed bytes: <c>FixtureRegeneration.The_committed_CF_bytes_are_what_the_generator_produces</c>
    /// pins the workbook to the generator, and
    /// <see cref="Every_cause_sits_on_its_own_row_in_exactly_one_of_the_two_workbooks"/> pins this
    /// table to the workbook.
    /// </remarks>
    private static readonly Cause[] Causes =
    [
        new(1, "out-of-profile-function", "BAHTTEXT($A1)=\"x\""),
        new(2, "excluded-rng", "RAND()>0.5"),
        new(3, "excluded-indirect", "INDIRECT(\"A\"&ROW())>0"),
        new(4, "excluded-offset", "OFFSET($A$1,0,0)>0"),
        new(5, "external-reference", "[1]Sheet1!$A$1>0"),
        new(6, "array-formula", "SUM($A$1:$A$3*$B$1:$B$3)>0"),
        new(7, "structured-reference", "Table1[@Col]>0"),
        new(8, "unresolvable-name", "$A1>nosuchname"),
        new(9, "structural-length", null),
        new(10, "structural-nesting", null),
        new(11, "structural-arguments", null),
        new(12, "parser-rejection", "$A1>>2"),
    ];

    /// <summary>The causes <c>input.xlsx</c> states — the eight desktop Excel loads.</summary>
    private static readonly string[] OpensKeys =
    [
        "out-of-profile-function",
        "excluded-rng",
        "excluded-indirect",
        "excluded-offset",
        "external-reference",
        "array-formula",
        "unresolvable-name",
        "structural-nesting",
    ];

    /// <summary>The priority of the <c>expression</c> rule whose condition breaches nothing.</summary>
    private const int EvaluablePriority = 13;

    /// <summary>The priority of the <c>notContainsBlanks</c> control under everything else.</summary>
    private const int ControlPriority = 14;

    /// <summary>The range the two lowest-priority rules cover: every row a cause sits on.</summary>
    private const string WholeColumn = "A1:A12";

    /// <summary>The two workbooks, as xUnit data.</summary>
    public static TheoryData<string> Workbooks =>
        new("input.xlsx", CfFixtureNames.ExpressionRefusedExcelRefusedFile);

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void Every_cause_sits_on_its_own_row_in_exactly_one_of_the_two_workbooks(string file)
    {
        // The fixture is one table of twelve causes stored in two files, and this is what makes
        // that a fact rather than a claim in a README: each workbook's rules are read off its own
        // parsed model and matched to the table by priority. A cause that moved rows, moved file or
        // lost its formula fails here.
        CfRunResult run = Run(file);

        run.Rules.Select(static rule => rule.Priority).ShouldBe(
            [.. Expected(file).Select(static cause => cause.Row), EvaluablePriority, ControlPriority],
            file);

        foreach (Cause cause in Expected(file))
        {
            CfRule rule = run.Rules.Single(candidate => candidate.Priority == cause.Row);

            rule.Type.ShouldBe(CfRuleType.Expression, cause.Key);
            CfRanges.Locate(CfFixtureNames.ExpressionRefusedSheet, rule.Ranges)
                .ShouldBe(Cell(Address(cause.Row)), cause.Key);

            if (cause.Formula is string formula)
            {
                rule.Operands.Select(static operand => operand.Str).ShouldBe([formula], cause.Key);
            }
        }

        // And the two rules under them, which are the same in both files.
        CfRule evaluable = run.Rules.Single(static rule => rule.Priority == EvaluablePriority);
        evaluable.Type.ShouldBe(CfRuleType.Expression);
        evaluable.Operands.Select(static operand => operand.Str).ShouldBe(["$A1>1"]);
        run.Rules.Single(static rule => rule.Priority == ControlPriority)
            .Type.ShouldBe(CfRuleType.NotContainsBlanks);
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void Each_refused_rule_raises_W2502_at_its_own_location(string file)
    {
        // Gate G1's second criterion — the report must "correctly flag 100% of
        // deliberately-unsupported fixtures" — over a file whose refusals differ only in their
        // cause. §5.11 raises the code once per refused rule when the sheet's rules are collected,
        // and the location is the rule's own ranges, so the count and the location set together are
        // "every cause reached the report, and each one is separable from the others".
        CfRunResult run = Run(file);
        IReadOnlyList<ReportWarning> raised = Raised(run);

        raised.Count.ShouldBe(Expected(file).Count + 1, file);
        Ordered(raised.Select(static warning => warning.Location)).ShouldBe(
            Ordered([.. Expected(file).Select(static cause => Cell(Address(cause.Row))), Cell(WholeColumn)]),
            file);

        raised.Select(static warning => warning.Severity).Distinct().ShouldBe([WarningSeverity.Warn], file);
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void The_report_cannot_yet_tell_the_twelve_causes_apart(string file)
    {
        // **A build with no engine can only say one thing, and this is it.** §5.11 gives W2502 a
        // `{reason}` hole so the report says *why* a CF expression was not evaluated, and the
        // section's list has twelve entries this fixture states one rule each for. The seam that
        // carries a cause now exists — <see cref="The_seam_carries_every_cause_to_its_own_rules_own_location"/>
        // drives each of the twelve through it — but no engine was produced for this run, and FS-11
        // §2.7's preflight refuses on that before it reaches any construct. Every rule therefore
        // refuses on the first cause on the list, and the twelve produce twelve copies of one
        // sentence.
        //
        // That is what this asserts — the *sameness*, not the wording. The wording is read from the
        // seam's own constant and from W2502's registered template, so neither a re-worded FS-04 row
        // nor a re-worded reason moves it; what moves it is a reason that varies by rule ON THE REAL
        // PATH, which is the phase that supplies an engine. This is not the guard that reddens on a
        // certified profile either: an engine whose profile is empty refuses every rule with
        // "function X is outside the formatting profile", twelve different X and twelve different
        // sentences.
        string[] halves = Template(CfWarnings.ExpressionNeedsRecalc).Split("{0}");

        halves.Length.ShouldBe(2, "W2502's template states exactly one hole, and it is §5.11's {reason}");

        string expected = halves[0] + CfUnavailableExpressionEvaluator.Reason + halves[1];
        List<string> said = [.. Raised(Run(file))
            .Select(static warning => warning.Message)
            .Distinct(StringComparer.Ordinal)];

        said.ShouldBe([expected], file);
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void The_seam_carries_every_cause_to_its_own_rules_own_location(string file)
    {
        // **The claim the front that landed the seam owes, and the one it can actually make.** Each
        // of this workbook's rules is refused for a cause of its own, stated by an injected
        // evaluator, and each cause has to arrive at the report once — at that rule's own location,
        // under that rule's own occurrence. That is FS-11 §2.7 (c)'s "refuses the rule, never the
        // conversion and never another rule", read from the report rather than from the interface.
        //
        // The causes are the test's words rather than a profile's: what is under test is the
        // carriage, and a fake that produced FS-11's own phrasing would be asserting that this
        // assembly can spell it. Twelve distinct strings is what makes a cause landing on the wrong
        // rule visible.
        CfRunResult source = Run(file);
        CfFakeExpressionEvaluator fake = new();
        Dictionary<string, string> causes = new(StringComparer.Ordinal);

        foreach (CfRule rule in source.Rules.Where(static rule => rule.Type == CfRuleType.Expression))
        {
            string formula = rule.Operands.Single().Str.ShouldNotBeNull();
            string cause = string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"cause of the rule at priority {rule.Priority}");

            causes[CfRanges.Locate(CfFixtureNames.ExpressionRefusedSheet, rule.Ranges).Ref.ShouldNotBeNull()] =
                cause;
            fake.Refusing(formula, cause);
        }

        CfRunResult run = Run(file, fake);

        // One warning per rule, each carrying its own rule's cause and its own rule's location. The
        // pairing is what this asserts: a front that raised twelve warnings with the right twelve
        // sentences in the wrong twelve places would pass a count and fail here.
        IReadOnlyList<string> said =
        [
            .. Raised(run)
                .Select(static warning => $"{warning.Location.ShouldNotBeNull().Ref} {warning.Message}")
                .Order(StringComparer.Ordinal),
        ];

        said.ShouldBe(
            [.. causes.Select(pair => $"{pair.Key} {Refusal(pair.Value)}").Order(StringComparer.Ordinal)],
            Case.Sensitive,
            file);

        // And the occurrence count is still one per rule: a cause per rule does not become an
        // occurrence per cause.
        run.Feature(Features.F_CF_Expression, FeatureStatus.Unsupported)
            .Count.ShouldBe(causes.Count, file);
    }

    /// <summary>W2502's whole message for a cause that belongs to the rule as a whole (§5.11).</summary>
    /// <param name="cause">The preflight cause.</param>
    /// <returns>The message.</returns>
    private static string Refusal(string cause) =>
        $"CF expression not evaluated ({cause}); rule not applied";

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void F_CF_expression_counts_one_unsupported_occurrence_per_refused_rule(string file)
    {
        // The other half of G1's criterion: a warning is a sentence, and the feature entry is the
        // machine-readable claim beside it. One occurrence per refused rule — the twelve causes'
        // share of it in this file, plus the evaluable rule — each with its own location, and the
        // detail §5.11's disposition gives.
        CfRunResult run = Run(file);
        FeatureEntry entry = run.Feature(Features.F_CF_Expression, FeatureStatus.Unsupported);

        entry.Count.ShouldBe(Expected(file).Count + 1, file);
        entry.Detail.ShouldBe(CfRuleCollection.ExpressionDetail, file);
        Ordered(entry.Locations).ShouldBe(
            Ordered([.. Expected(file).Select(static cause => Cell(Address(cause.Row))), Cell(WholeColumn)]),
            file);

        // Not `rendered`, and not `approximated`: §5.11 gives a refused rule exactly one status.
        run.HasFeature(Features.F_CF_Expression, FeatureStatus.Rendered).ShouldBeFalse(file);
        run.HasFeature(Features.F_CF_Expression, FeatureStatus.Approximated).ShouldBeFalse(file);
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void A_refused_rule_does_not_take_the_sheet_down_with_it(string file)
    {
        // The contrast with FS-11 §3.3 step 3, which refuses a whole workbook for one violation.
        // Here the control at the lowest priority is not an `expression` rule at all, so no
        // milestone of this programme refuses it — and its claim on every row a cause sits on is
        // what makes "the refusal is per rule" answerable *now* rather than at 3f.
        CfRunResult run = Run(file);

        foreach (Cause cause in Causes)
        {
            string address = Address(cause.Row);

            run.MatchedPriorities(address).ShouldBe([ControlPriority], cause.Key);
            run.ClaimedBy(address).ShouldBe(
                [(CfFacet.FontItalic, ControlPriority), (CfFacet.FontColor, ControlPriority)],
                cause.Key);
        }
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void No_refused_rule_claims_a_facet_or_has_its_dxf_graded(string file)
    {
        // One rule may not appear in the report twice saying opposite things. Every `expression`
        // rule here carries a `@dxfId` — the causes claim `font.bold` + `fill` and the evaluable
        // rule claims `fill` + `border.left`, both of which would outrank the control if they
        // matched — and §6 grading any of them `rendered` would vouch for a composition §7 never
        // performs, at the same location as the `F-CF-expression` `unsupported` on the same rule.
        // What is left is the control's own dxf, which §7 really does compose.
        CfRunResult run = Run(file);

        List<int?> claimed = [.. run.Rules
            .Where(static rule => rule.Type == CfRuleType.Expression)
            .Select(static rule => rule.DxfId)
            .Distinct()
            .OrderBy(static id => id)];

        claimed.ShouldBe([0, 1], file);

        run.Feature(Features.F_CF_Dxf, FeatureStatus.Rendered).Count.ShouldBe(1, file);
        run.HasFeature(Features.F_CF_Dxf, FeatureStatus.Approximated).ShouldBeFalse(file);
    }

    [Fact]
    public void The_evaluable_rule_is_refused_at_this_milestone_too()
    {
        // **The guard phase 3f reddens.** `$A1>1` states no function at all, so it breaches nothing
        // on FS-11 §3.3's list and nothing in §3.2 — it is the rule FS-04's Fixtures table calls
        // "a rule the formatting profile does accept", and the one that separates "this front
        // refuses the rules §5.11 names" from "this front refuses every expression rule".
        //
        // It is refused today, and it is still refused at phase 3d: that phase depends on neither
        // the native adapter nor the profile certification, so at its merge point every rule fails
        // before it can evaluate. Phase 3e has since certified the profile, and `$A1>1` names no
        // function for it to certify anyway — what still refuses this rule here is that the run
        // below composes no evaluator at all (FS-11 §2.7 (g) case 1), which is a property of that
        // call and not of any build artefact: nothing this assembly references probes for a
        // library, so no shim build could move it. Phase 3f
        // is the join of the two, and it is where this rule renders: it claims `fill` and
        // `border.left` at priority 13, ahead of the control, and drops out of every count above.
        CfRunResult run = Run("input.xlsx");
        CfRule evaluable = run.Rules.Single(static rule => rule.Priority == EvaluablePriority);

        evaluable.DxfId.ShouldBe(1);

        // Taken at `A2`, and the cell is the assertion. §5.11's origin is the top-left of the
        // first range — `A1` — and §5.1's Δ rule shifts every relative part of every reference
        // in it, so `$A1>1` asks `$A{n}>1` at `A{n}`, of a cell the generator fills with `n`.
        // At `A1` that is `1 > 1`: false at 3f exactly as it is today, so this line taken there
        // would pass through the flip it is here to catch. Each of `A2:A12` is a cell the rule
        // matches once the adapter and the certified profile are both present.
        run.At("A2").Matched.ShouldNotContain(rule => rule.Priority == EvaluablePriority);
        run.Feature(Features.F_CF_Expression, FeatureStatus.Unsupported)
            .Locations.ShouldContain(Cell(WholeColumn));
    }

    [Fact]
    public void The_refusals_alone_take_the_run_to_exit_2()
    {
        // FS-09 §4: an `unsupported` occurrence is what reaches `unsupported-content`, and FS-00 §8
        // maps that to 2. Asserted on `input.xlsx` because that workbook's *only* `unsupported`
        // occurrence is `F-CF-expression`'s — its external-link part is reported `skipped`, which
        // does not reach exit 2, and the table part that would have is in the other file for
        // exactly this reason.
        //
        // Read off the **detect-only** report and not off `Report`, which is the whole point: FS-01
        // §2.2's stage is the one that would record `F-PARSE-tables` `unsupported`, and a report
        // taken before it ran could not hold that occurrence whatever the package carried. So this
        // is a report the assertion can fail in — move the `tables` part into this workbook and the
        // list below gains a second id.
        CompatibilityReport report = Run("input.xlsx").DetectOnly();

        report.Features
            .Where(static entry => entry.Status == FeatureStatus.Unsupported)
            .Select(static entry => entry.Id)
            .ShouldBe([Features.F_CF_Expression]);

        report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);
        report.Result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void The_parts_two_causes_need_are_reported_as_FS_01_reports_them()
    {
        // Two causes are causes only because the package says so: `[1]Sheet1!$A$1` indexes a book
        // the `externalLinks` part declares, and `Table1[@Col]` names a table the `tables` part
        // defines. Without them the preflight would meet an unresolvable name, which row 8 already
        // states — so both parts are the fixture's, and both are detect-only to FS-01 §2.2. Their
        // report lines are asserted here rather than left as background, because one of them is an
        // `unsupported` occurrence and the test above depends on which file it is in.
        //
        // Each half also asserts the part the *other* workbook carries is absent, which is what
        // makes "one part per workbook" a fact rather than a remark in the README.
        CompatibilityReport opens = Run("input.xlsx").DetectOnly();

        Count(opens, ParseWarnings.ExternalLinksPresent).ShouldBe(1);
        Entry(opens, Features.F_PARSE_ExternalLinksDetect, FeatureStatus.Skipped).Count.ShouldBe(1);
        Entry(opens, Features.F_PARSE_ExternalLinksRefresh, FeatureStatus.Skipped).Count.ShouldBe(1);
        Has(opens, Features.F_PARSE_Tables, FeatureStatus.Unsupported).ShouldBeFalse();

        CompatibilityReport refused = Run(CfFixtureNames.ExpressionRefusedExcelRefusedFile).DetectOnly();

        Count(refused, ParseWarnings.TableFormattingNotApplied).ShouldBe(1);
        Entry(refused, Features.F_PARSE_Tables, FeatureStatus.Unsupported).Count.ShouldBe(1);
        Has(refused, Features.F_PARSE_ExternalLinksDetect, FeatureStatus.Skipped).ShouldBeFalse();
    }

    [Fact]
    public void Reaching_the_detect_only_stage_twice_does_not_double_its_rows()
    {
        // `DetectOnlyParts.Report` is idempotent per part and *not* per call: both of its guards
        // are method-locals, so the engine's pipeline calls it once and a second call over one
        // graph reports every part again.
        // `The_parts_two_causes_need_are_reported_as_FS_01_reports_them` above reads each of its
        // occurrence counts as exactly 1, and those are statements about the package only while
        // `CfRunResult` latches the stage — without the latch they would measure how many times
        // an author reached for the report instead. That test builds a fresh run per call and so
        // never meets the trap; this row is the one that does. Drop the latch and it reddens at 2.
        CfRunResult run = Run("input.xlsx");

        run.DetectOnly();
        CompatibilityReport again = run.DetectOnly();

        Count(again, ParseWarnings.ExternalLinksPresent).ShouldBe(1);
        Entry(again, Features.F_PARSE_ExternalLinksDetect, FeatureStatus.Skipped).Count.ShouldBe(1);
    }

    [Fact]
    public void The_workbook_Excel_refuses_declares_the_refusal_where_the_ledger_can_cite_it()
    {
        // `spec/fixtures/README.md` §4 step 4: a refusal is "by design" only if a README says so,
        // and the probe driver can never promote one on its own — so the declaration and the
        // ledger row have to agree, and nothing else in the tree holds these two together for this
        // fixture. `Fs04FixtureWiringTests` pins the same pair for the two CF fixtures whose
        // `input.xlsx` Excel refuses; this workbook is the third, and the first that is not an
        // `input.xlsx`.
        string readme = File.ReadAllText(
            Path.Combine(LayoutRepoPaths.Fixture(CfFixtureNames.ExpressionRefused), "README.md"));

        readme.ShouldContain("refuses-by-design", Case.Sensitive);
        readme.ShouldContain(CfFixtureNames.ExpressionRefusedExcelRefusedFile, Case.Sensitive);
        readme.ShouldContain("FS-04-cf-evaluation-fixture-load.md", Case.Sensitive);

        // The ledger's own row, by path — sliced to *that* row and not to the rest of the file,
        // because 44 other rows carry the same verdict and a whole-file search would pass on any
        // one of them. A re-probe that demoted this one back to `refuses-undeclared` fails here as
        // well as at `fixture-verdicts check`.
        string ledger = LayoutRepoPaths.Doc("spec/excel-verdicts.json");
        int row = ledger.IndexOf(
            "spec/fixtures/" + CfFixtureNames.ExpressionRefused + "/"
            + CfFixtureNames.ExpressionRefusedExcelRefusedFile,
            StringComparison.Ordinal);

        row.ShouldBeGreaterThanOrEqualTo(0, "the second workbook owes its own ledger row (XLV030)");

        int next = ledger.IndexOf("\"path\":", row, StringComparison.Ordinal);
        string entry = next < 0 ? ledger[row..] : ledger[row..next];

        entry.ShouldContain("\"verdict\": \"refuses-by-design\"", Case.Sensitive);
    }

    [Fact]
    public void Each_structural_cause_is_one_past_the_FS_11_limit_it_names()
    {
        // §3.2's three limits are the one part of the preflight list a fixture can state without
        // naming a function, and a formula that merely "looks long" states nothing — so each of the
        // three is measured off the committed bytes and held to FS-11's own numbers, read out of
        // FS-11 rather than copied here. Each one passes its own limit by one and stays inside the
        // other two, which is what stops a reader having to decide which limit a row is about; the
        // separation is the same claim `CapFixtureTests.Each_fixture_is_over_one_cap_and_under_the_other_two`
        // makes for FS-04 §8's three.
        (int length, int depth, int arguments) = Fs11StructuralLimits();

        string longFormula = FormulaOn(9);
        string nested = FormulaOn(10);
        string manyArguments = FormulaOn(11);

        longFormula.Length.ShouldBe(length + 1);
        Depth(longFormula).ShouldBeLessThanOrEqualTo(depth);
        Arguments(longFormula).ShouldBeLessThanOrEqualTo(arguments);

        Depth(nested).ShouldBe(depth + 1);
        nested.Length.ShouldBeLessThanOrEqualTo(length);
        Arguments(nested).ShouldBeLessThanOrEqualTo(arguments);

        Arguments(manyArguments).ShouldBe(arguments + 1);
        manyArguments.Length.ShouldBeLessThanOrEqualTo(length);
        Depth(manyArguments).ShouldBeLessThanOrEqualTo(depth);
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void The_same_bytes_produce_the_same_report_twice(string file)
    {
        // FS-00 §3 R4, and it is not a formality in this class: the two rows that read W2502's
        // locations and `F-CF-expression`'s sort both sides through `Ordered` before comparing —
        // deliberately, so the report's own sequence is not what decides their answer. That leaves
        // the sequence itself pinned by nothing here, over a file that raises one code thirteen
        // times and then adds the detect-only stage's rows beside them. This is the row that pins
        // it: same bytes, same report, including the order the two stages wrote it in.
        CompatibilityReportSerializer.ToJson(Run(file).DetectOnly())
            .ShouldBe(CompatibilityReportSerializer.ToJson(Run(file).DetectOnly()), file);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_second_workbook_reads_the_same_under_any_current_culture(string culture)
    {
        // FS-00 §3 R4 against the host rather than against the clock, over the one workbook the
        // tree-wide sweep cannot reach. `CfEvaluatorTests.Evaluating_under_any_current_culture_changes_nothing`
        // walks `CfFixtureNames.All`, which this fixture joined — but it takes `CfRun.Of(fixture)`,
        // and that is each fixture's `input.xlsx`. The four causes desktop Excel will not load sit
        // in the *second* workbook, so every claim this class makes about them is otherwise
        // asserted under one culture only.
        //
        // These two cultures are the ones with somewhere to land here: tr-TR parts `i` from `I`,
        // which a case-sensitive read of `Table1[@Col]`'s name or of the `tables` part's inline
        // header would show, and both read a decimal comma, which is what the 256-operand `CHOOSE`
        // row and the 8,193-character one are made of. The comparison is against the invariant run
        // rather than against a written-out expectation, so this states one thing — the culture
        // changes nothing — and never a second copy of what the rows above assert.
        //
        // The baseline is taken under the invariant culture explicitly rather than under whatever
        // the host happens to be set to, so the two sides are a known pair on every box.
        string invariant = InCulture(
            CultureInfo.InvariantCulture,
            static () => Describe(CfFixtureNames.ExpressionRefusedExcelRefusedFile));

        string foreign = InCulture(new CultureInfo(culture), () =>
        {
            // The control, in the same block, and the reason the neighbouring culture suites in
            // this assembly carry one: the repo-wide `InvariantGlobalization` is `true`
            // (`Directory.Build.props`), and under it a named culture carries invariant data — so
            // the comparison below would be two identical runs and would pass forever. This project
            // opts out in its own csproj, and this line is what says so where the assertion is
            // rather than in a props file the reader never opens.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5", culture);

            return Describe(CfFixtureNames.ExpressionRefusedExcelRefusedFile);
        });

        foreign.ShouldBe(invariant, culture);
    }

    [Fact]
    public void The_causes_this_class_asserts_are_the_ones_the_README_tables()
    {
        // `Causes` above is a second copy of the fixture's cause table — the generator's own list
        // is `internal` to another assembly, so this class restates it and the committed bytes are
        // what hold the two together. The README is a *third* copy, and it is the one a reader
        // meets first: it is where "twelve causes, one per row" is stated in words, and nothing
        // was holding it to either of the other two. A cause dropped from the generator and from
        // this table together would leave the README describing a fixture that no longer exists,
        // and every assertion in this class would still pass.
        //
        // Read as a table rather than searched for as text: the row number is the `@priority` and
        // the formula is the cause, so both are compared. Rows 13 and 14 state their numbers in
        // bold and are deliberately not matched — they are not causes, and the two rows that
        // assert them are `Every_cause_sits_on_its_own_row_in_exactly_one_of_the_two_workbooks`'
        // closing lines.
        Dictionary<int, string> tabled = [];
        foreach (string line in File.ReadAllLines(Path.Combine(
            LayoutRepoPaths.Fixture(CfFixtureNames.ExpressionRefused), "README.md")))
        {
            // No `matchTimeout`, for the reason `Fs11StructuralLimits` gives: wall-clock over this
            // repo's own committed markdown can only fire for the wrong reason.
            Match match = Regex.Match(line, @"^\|\s*(\d+)\s*\|([^|]*)\|([^|]*)\|\s*$", RegexOptions.None);
            if (match.Success)
            {
                tabled.Add(
                    int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                    match.Groups[3].Value.Trim());
            }
        }

        tabled.Keys.OrderBy(static row => row).ShouldBe(Causes.Select(static cause => cause.Row));

        foreach (Cause cause in Causes)
        {
            // The nine causes that are a formula are held to it character for character. The three
            // §3.2 structural ones are thousands of characters of repetition and the README states
            // what they are made of instead, which `Each_structural_cause_is_one_past_the_FS_11_limit_it_names`
            // measures off the bytes — so here they owe a row and not a quotation.
            if (cause.Formula is string formula)
            {
                tabled[cause.Row].ShouldBe("`" + formula + "`", cause.Key);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public void The_README_splits_the_causes_between_the_files_the_way_the_bytes_do(string file)
    {
        // The README states the split twice — once as prose about which shapes desktop Excel
        // declines, and once as a table naming the causes each file carries — and the second is the
        // one a reader counts off. Nothing held it to anything: a cause that moved file keeps its
        // row and its priority (that is the fixture's own rule), so
        // `Every_cause_sits_on_its_own_row_in_exactly_one_of_the_two_workbooks` re-reads both
        // workbooks and passes either way, and `The_causes_this_class_asserts_are_the_ones_the_README_tables`
        // reads the *first* table, which says nothing about files.
        //
        // It is worth its own row because the split is not presentation. `The_refusals_alone_take_the_run_to_exit_2`
        // rests on the `tables` part being in the other workbook, and the README's §"Ground truth"
        // paragraph explains the choice by pointing at this table — so a stale row here is a
        // reader's only account of why `input.xlsx` has a single cause for its exit code.
        string row = File.ReadAllLines(Path.Combine(
                LayoutRepoPaths.Fixture(CfFixtureNames.ExpressionRefused), "README.md"))
            .Where(line => line.StartsWith("| `" + file + "`", StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        // Bounded at the first `·`, because the cell goes on to say "rows 13 and 14" and those two
        // numbers are not causes — the same two the first table deliberately writes in bold.
        Match causes = Regex.Match(row, @"causes ([0-9, ]+)", RegexOptions.None);

        causes.Success.ShouldBeTrue(file);

        causes.Groups[1].Value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static number => int.Parse(number, CultureInfo.InvariantCulture))
            .ShouldBe(Expected(file).Select(static cause => cause.Row), file);
    }

    [Fact]
    public void The_README_names_both_phases_that_move_these_expectations()
    {
        // Every guard above asserts today's behaviour and names the phase that reddens it; a reader
        // who starts at the fixture rather than at the test has to find the same two phases there.
        // `CF/expression-budget` carries this row already — the amendment that split this
        // programme's expectations in two asks for 3d and 3f by name in *both* READMEs, and one
        // file holding them is half of that. This is what stops either README describing a
        // milestone the suite has already left.
        string readme = File.ReadAllText(Path.Combine(
            LayoutRepoPaths.Fixture(CfFixtureNames.ExpressionRefused), "README.md"));

        readme.ShouldContain("phase 3d", Case.Sensitive);
        readme.ShouldContain("phase 3f", Case.Sensitive);
        readme.ShouldContain(CfWarnings.ExpressionNeedsRecalc, Case.Sensitive);
        readme.ShouldContain(Features.F_CF_Expression, Case.Sensitive);
    }

    /// <summary>
    /// Everything one workbook decides, as text — the rules it states, what each row of it ends up
    /// claiming, and the report both stages wrote.
    /// </summary>
    /// <param name="file">The workbook.</param>
    /// <returns>The description, formatted invariantly so only the run's own strings can move it.</returns>
    private static string Describe(string file)
    {
        CfRunResult run = Run(file);
        List<string> lines =
        [
            .. run.Rules.Select(static rule => string.Create(
                CultureInfo.InvariantCulture,
                $"{rule.Priority}|{rule.Type}|{rule.DxfId}|{Operands(rule)}")),
            .. Causes.Select(cause => string.Create(
                CultureInfo.InvariantCulture,
                $"{Address(cause.Row)}:{Claimed(run, Address(cause.Row))}")),
            CompatibilityReportSerializer.ToJson(run.DetectOnly()),
        ];

        return string.Join("\n", lines);

        static string Operands(CfRule rule) =>
            string.Join("~", rule.Operands.Select(static operand => operand.Str));

        static string Claimed(CfRunResult run, string address) => string.Join(
            ",",
            run.MatchedPriorities(address)
                .Select(static priority => priority.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Runs <paramref name="body"/> under one ambient culture, then restores the host's.</summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="culture">The culture to run under.</param>
    /// <param name="body">The work.</param>
    /// <returns>What the body produced.</returns>
    /// <remarks>
    /// The same shape as <c>AlignmentCultureInvarianceTests.InCulture</c> and
    /// <c>CfCompositionCultureInvarianceTests.InCulture</c>, restated rather than shared for the
    /// reason those two are not shared with each other: a helper every culture suite in the
    /// assembly reached for would make the ambient culture one class's property.
    /// </remarks>
    private static T InCulture<T>(CultureInfo culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>The causes one of the two workbooks states, in priority order.</summary>
    private static IReadOnlyList<Cause> Expected(string file) =>
        string.Equals(file, "input.xlsx", StringComparison.Ordinal)
            ? [.. Causes.Where(static cause => OpensKeys.Contains(cause.Key, StringComparer.Ordinal))]
            : [.. Causes.Where(static cause => !OpensKeys.Contains(cause.Key, StringComparer.Ordinal))];

    /// <summary>The formula of the rule at one priority, taken from whichever workbook holds it.</summary>
    private static string FormulaOn(int priority)
    {
        Cause cause = Causes.Single(candidate => candidate.Row == priority);
        string file = OpensKeys.Contains(cause.Key, StringComparer.Ordinal)
            ? "input.xlsx"
            : CfFixtureNames.ExpressionRefusedExcelRefusedFile;

        return Run(file).Rules.Single(rule => rule.Priority == priority).Operands.Single().Str
            .ShouldNotBeNull();
    }

    /// <summary>
    /// FS-11 §3.2's three structural parser limits, read out of the document that states them.
    /// </summary>
    /// <returns>The maximum formula length, nesting depth and argument count.</returns>
    /// <remarks>
    /// Read rather than copied for the reason <c>ExpressionDetectFixtureTests</c> reads FS-04's
    /// W2502 form: a fixture built to pass a limit has to move when the limit does, and a number
    /// transcribed into a test is a second copy that cannot.
    /// </remarks>
    private static (int Length, int Depth, int Arguments) Fs11StructuralLimits()
    {
        string document = LayoutRepoPaths.Doc("docs/FS/FS-11-recalculation.md");
        // No `matchTimeout`: it is wall-clock rather than CPU time, so over this repo's own
        // committed markdown it can only fire for the wrong reason — `RegexMatchTimeoutPolicyTests`
        // is the pin, and this class would have put the shape straight back.
        Match match = Regex.Match(
            document,
            @"formula text length ≤ ([\d,]+) characters, function nesting depth ≤ ([\d,]+), "
            + @"arguments per function ≤ ([\d,]+)",
            RegexOptions.None);

        match.Success.ShouldBeTrue("FS-11 §3.2 is where this fixture's three structural causes are capped");

        return (Number(match, 1), Number(match, 2), Number(match, 3));

        static int Number(Match match, int group) => int.Parse(
            match.Groups[group].Value.Replace(",", string.Empty, StringComparison.Ordinal),
            CultureInfo.InvariantCulture);
    }

    /// <summary>The deepest parenthesis nesting a formula reaches — its function nesting depth.</summary>
    /// <param name="formula">The formula text.</param>
    /// <returns>The depth; 0 for a formula that calls nothing.</returns>
    /// <remarks>
    /// Parentheses rather than function names because that is what a parser counts, and none of the
    /// three formulas this is used on carries a quoted string — so no <c>(</c> here is inside one.
    /// </remarks>
    private static int Depth(string formula)
    {
        int depth = 0;
        int deepest = 0;
        foreach (char character in formula)
        {
            if (character == '(')
            {
                deepest = Math.Max(deepest, ++depth);
            }
            else if (character == ')')
            {
                depth--;
            }
        }

        return deepest;
    }

    /// <summary>The most arguments any one function call in a formula takes.</summary>
    /// <param name="formula">The formula text.</param>
    /// <returns>The count; 0 for a formula that calls nothing.</returns>
    private static int Arguments(string formula)
    {
        var separators = new Stack<int>();
        int most = 0;
        foreach (char character in formula)
        {
            if (character == '(')
            {
                separators.Push(0);
            }
            else if (character == ',' && separators.Count > 0)
            {
                separators.Push(separators.Pop() + 1);
            }
            else if (character == ')' && separators.Count > 0)
            {
                most = Math.Max(most, separators.Pop() + 1);
            }
        }

        return most;
    }

    /// <summary>
    /// Locations in one order, so two sets can be compared without the report's own ordering — which
    /// is <c>ReportBuilder</c>'s and not this fixture's — deciding the answer.
    /// </summary>
    /// <param name="locations">The locations.</param>
    /// <returns>Their text, ordinal-ascending.</returns>
    private static List<string> Ordered(IEnumerable<ReportLocation?> locations) =>
        [.. locations.Select(static location => location?.ToString() ?? string.Empty)
            .OrderBy(static text => text, StringComparer.Ordinal)];

    /// <summary>How many times a sealed report carries one warning code.</summary>
    /// <param name="report">The report.</param>
    /// <param name="code">The code.</param>
    /// <returns>The count.</returns>
    /// <remarks>
    /// The three FS-01 §2.2 assertions read a <see cref="CompatibilityReport"/> rather than a
    /// <see cref="CfRunResult"/>, because the rows they are about are recorded by a stage
    /// <c>CfRun</c> does not run — so <see cref="CfRunResult.DetectOnly"/> hands back a report and
    /// these three are its accessors. Same shape as <c>CfRunResult</c>'s own.
    /// </remarks>
    private static int Count(CompatibilityReport report, string code) =>
        report.Warnings.Count(warning => string.Equals(warning.Code, code, StringComparison.Ordinal));

    /// <summary>The one entry for an id and status, failing the test when it is not exactly one.</summary>
    /// <param name="report">The report.</param>
    /// <param name="id">The feature id.</param>
    /// <param name="status">The status.</param>
    /// <returns>The entry.</returns>
    private static FeatureEntry Entry(CompatibilityReport report, string id, FeatureStatus status) =>
        report.Features
            .Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status)
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>Whether a report carries any entry for an id and status.</summary>
    /// <param name="report">The report.</param>
    /// <param name="id">The feature id.</param>
    /// <param name="status">The status.</param>
    /// <returns>Whether one is there.</returns>
    private static bool Has(CompatibilityReport report, string id, FeatureStatus status) =>
        report.Features.Any(entry =>
            string.Equals(entry.Id, id, StringComparison.Ordinal) && entry.Status == status);

    /// <summary>Every W2502 one workbook raised, in the order the report carries them.</summary>
    private static IReadOnlyList<ReportWarning> Raised(CfRunResult run) =>
        [.. run.Warnings.Where(static warning =>
            string.Equals(warning.Code, CfWarnings.ExpressionNeedsRecalc, StringComparison.Ordinal))];

    /// <summary>W2502's registered template, which <c>CfWarningsTests</c> holds to FS-04's row.</summary>
    private static string Template(string code) => CfWarnings.Rows
        .Single(row => string.Equals(row.Code, code, StringComparison.Ordinal))
        .Template;

    /// <summary>The single cell a cause's rule covers.</summary>
    private static string Address(int row) =>
        string.Create(CultureInfo.InvariantCulture, $"A{row}");

    /// <summary>A location on the fixture's one sheet.</summary>
    private static ReportLocation Cell(string reference) =>
        ReportLocation.ForCell(CfFixtureNames.ExpressionRefusedSheet, reference);

    private static CfRunResult Run(string file) =>
        CfRun.Of(CfFixtureNames.ExpressionRefused, file: file);

    /// <summary>The same workbook with FS-04 §5.11's seam filled by a stand-in.</summary>
    /// <param name="file">The workbook inside the fixture's directory.</param>
    /// <param name="expressions">The stand-in engine.</param>
    /// <returns>The outcome.</returns>
    private static CfRunResult Run(string file, ICfExpressionEvaluator expressions) =>
        CfRun.Of(CfFixtureNames.ExpressionRefused, file: file, expressions: expressions);
}
