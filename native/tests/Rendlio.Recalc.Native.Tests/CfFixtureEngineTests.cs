using System.Text.Json.Nodes;
using Rendlio.Engine;
using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// <b>The CF fixtures measured through the real engine.</b> FS-04 §5.11's seam, filled with a live
/// <see cref="NativeRecalcEngine"/> and the certified <c>scopes.formatting</c> of
/// <c>spec/recalc-profile-v1.yaml</c>, over the five committed <c>spec/fixtures/CF/</c> workbooks
/// the RE-1153 programme built for it. The sixth, <c>CF/expression-budget</c>, has no committed
/// bytes — <c>gen.json</c> is the fixture and its generator is an <c>internal</c> of
/// <c>tests/Rendlio.Layout.Tests</c> this lane cannot reach — and is filed as owed rather than
/// skipped.
/// </summary>
/// <remarks>
/// <para><b>Why the lane, and not <c>rendlio.sln</c>.</b> Every assertion below needs the shim
/// present, and this project fails rather than skips without it — the reason its csproj gives at
/// length. <c>tests/Rendlio.Layout.Tests</c> already asserts the same fixtures twice: once for the
/// run that composes <em>no</em> evaluator, and once through a fake that looks its answers up in
/// each workbook's Excel-saved helper block. This file is the third reading and the only one that
/// can say a <em>real</em> engine agrees.</para>
/// <para><b>What it deliberately does NOT assert, and why.</b> It never claims that
/// <c>rendlio sheets convert</c> or <c>diagnose</c> produce these results, because nothing here
/// runs either verb. When the RE-1153 acceptance measured them on 2026-12-09 they composed no
/// engine at all: <c>WorkbookConversion</c> and <c>WorkbookInspection</c> both called
/// <see cref="RecalcCfExpressionEvaluator.Create(WorkbookModel, DateOnly, ResourceGovernor, Func{IRecalcEngine?}?)"/>
/// without an <c>engineFactory</c>, and it answered FS-11 §2.7 (g) case 1 without probing,
/// whatever was on disk. <b>RE-1460 has since made that a statement about those runs rather than
/// about the build</b>: the null branch now composes FS-11 §4's native adapter and probes
/// §5.3's <c>runtimes/&lt;rid&gt;/native/</c>, so a wired host is no longer hypothetical. A lane
/// that converts a workbook with the library actually loaded is filed as RE-1490; the evidence for
/// what the shipped verbs did before RE-1460 is
/// the unpublished test-results note RE-1153/acceptance.
/// The composition below — an evaluator built over a real engine and handed to
/// <see cref="CfEvaluator.Create"/> — is what a wired host would compose, so these tests measure the
/// join of the programme's phases and not the CLI.</para>
/// <para><b>The walk is the per-cell one.</b> Each rule's own ranges are visited cell by cell
/// through <see cref="CfEvaluator.Evaluate(CellRef)"/>, which is FS-03 §4.2(d)'s used-range shape
/// and the second cap caller FS-11 §2.7 (f) admits. It is used here because it needs no layout
/// stage behind it; §2.7 (b)'s per-rule pass is a different request shape and
/// <c>ExpressionBudgetFixtureTests</c> is where the two are held side by side.</para>
/// </remarks>
public sealed class CfFixtureEngineTests
{
    /// <summary>
    /// One fixture's run: the sealed report, and every cell each sheet's rules painted.
    /// </summary>
    /// <param name="Report">The FS-09 report, sealed in diagnose mode so `rendered` rows survive.</param>
    /// <param name="Painted">Addresses that claimed a facet, by sheet name, in A1 and sorted.</param>
    /// <param name="Evaluator">FS-11 §2.7 (h)'s block, or null where no rule needed an engine.</param>
    private sealed record Run(
        CompatibilityReport Report,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Painted,
        ExpressionEvaluatorReport? Evaluator);

    [Fact]
    public void Expression_gantt_refuses_nothing_and_renders_all_four_rules()
    {
        Run run = Of("expression-gantt");

        // The fixture's README puts this at "RE-1153 phase 3f": W2502 absent and the match grid
        // rendered through the real engine at --reference-date 2026-09-11. Every function the four
        // rules state — TODAY through the `today` defined name, WEEKDAY and AND — is certified.
        W2502(run).ShouldBeEmpty();
        Feature(run, Features.F_CF_Expression, FeatureStatus.Rendered).ShouldBe(4);
        Feature(run, Features.F_CF_Expression, FeatureStatus.Unsupported).ShouldBe(0);

        ExpressionEvaluatorReport block = run.Evaluator.ShouldNotBeNull();
        block.Name.ShouldBe("Formualizer");
        block.Prepared.ShouldBe(4);
        block.Refused.ShouldBe(0);

        // The today rule's column, from the README's match grid: N is 2026-09-11 and every one of
        // the twelve task rows is `t` there. A Δ applied on the wrong axis loses this column.
        IReadOnlyList<string> painted = run.Painted["Gantt"];
        foreach (int row in Enumerable.Range(2, 12))
        {
            painted.ShouldContain("N" + row.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        // H and I are the first weekend and are painted for every task row; G2 is not painted by
        // any of the three — the grid's row 2 reads `b b b . w w` across D..I — so a build that
        // painted a whole rectangle rather than the matched set fails here.
        painted.ShouldContain("H2");
        painted.ShouldContain("I2");
        painted.ShouldNotContain("G2");
    }

    [Fact]
    public void Defined_name_today_resolves_both_scopes_and_refuses_only_the_name_it_cannot_evaluate()
    {
        Run run = Of("defined-name-today");

        // The fixture's README, phase 3f: "the `cellIs` rule applies to A2 A3 A5 and the Sheet1
        // `=A2=today` rule matches A2; on Sheet2 `=A2=today` resolves the SHEET-SCOPED name and
        // applies to A5 alone". Sheet2's set is what tells the two `today` names apart — a build
        // resolving the workbook-scoped one there paints a different cell.
        run.Painted["Sheet1"].ShouldBe(["A2", "A3", "A5"], Case.Sensitive);
        run.Painted["Sheet2"].ShouldBe(["A5"], Case.Sensitive);

        Feature(run, Features.F_CF_CellisExpr, FeatureStatus.Rendered).ShouldBe(1);
        Feature(run, Features.F_CF_Expression, FeatureStatus.Rendered).ShouldBe(2);

        // "W2502 never reaches zero on this workbook, which is the difference between this fixture
        // and CF/expression-gantt" — `=A2>bad` stays refused, because `bad` is INDIRECT("A1") and
        // INDIRECT is excluded by design. The engine names the NAME rather than the function it
        // wraps, which is the shape a defined name's refusal takes and is recorded as measured.
        ReportWarning warning = W2502(run).ShouldHaveSingleItem();
        warning.Message.ShouldContain("defined name 'bad' could not be evaluated");
        warning.Location.ShouldNotBeNull().Sheet.ShouldBe("Sheet1");
        Feature(run, Features.F_CF_Expression, FeatureStatus.Unsupported).ShouldBe(1);
    }

    [Fact]
    public void Cellis_computed_evaluates_six_operands_and_refuses_the_excluded_one_by_name()
    {
        Run run = Of("cellis-computed");

        Feature(run, Features.F_CF_CellisExpr, FeatureStatus.Rendered).ShouldBe(6);
        Feature(run, Features.F_CF_CellisExpr, FeatureStatus.Unsupported).ShouldBe(1);

        // FS-04 §5.11's per-formula `{reason}` shape, from a real preflight rather than a
        // stand-in: a cause belonging to ONE operand names that operand.
        ReportWarning warning = W2502(run).ShouldHaveSingleItem();
        warning.Message.ShouldContain("operand 'INDIRECT(\"A1\")'");
        warning.Message.ShouldContain("INDIRECT is on the excluded-by-design list");

        // Column D's operand is `B1*2`, relative on both parts, and the fixture's helper block
        // records six different values for it — so a front that asked once at the rule's anchor
        // would paint one of the six everywhere. D2..D5 painted and D6/D7 not is the Δ moving.
        IReadOnlyList<string> painted = run.Painted["Computed"];
        painted.ShouldContain("D2");
        painted.ShouldContain("D5");
        painted.ShouldNotContain("D6");
    }

    [Fact]
    public void Cfvo_formula_evaluates_every_absolute_threshold_and_leaves_open_44_where_it_was()
    {
        Run run = Of("cfvo-formula");

        // The README's count paragraph: blocks C, D and E state FIVE `formula` thresholds between
        // them and are THREE rules, and FS-11 §2.7 (h) rule 3 counts rules. With the engine
        // present all three prepare and all three evaluate.
        Feature(run, Features.F_CF_CfvoFormula, FeatureStatus.Rendered).ShouldBe(3);
        W2502(run).ShouldBeEmpty();

        ExpressionEvaluatorReport block = run.Evaluator.ShouldNotBeNull();
        block.Prepared.ShouldBe(3);
        block.Evaluated.ShouldBe(3);
        block.Refused.ShouldBe(0);

        // Block F is FS-04 Open 44's relative reference, refused BEFORE the engine is asked — so it
        // is in neither count above and draws W2501 rather than W2502. An engine that started
        // answering for it would be answering a question Open 44 has not decided.
        ReportWarning open44 = run.Report.Warnings
            .Where(w => w.Code == "W2501")
            .ToList()
            .ShouldHaveSingleItem();
        open44.Location.ShouldNotBeNull().Ref.ShouldBe("F2:F10");
        open44.Message.ShouldContain("cfvo 1 (formula)");
    }

    [Fact]
    public void Expression_refused_tells_its_causes_apart_which_is_what_needed_a_real_preflight()
    {
        Run run = Of("expression-refused");

        // The fixture's README names this measurement and says who owes it: "What no test in
        // rendlio.sln can assert is that a REAL preflight assigns the causes in this file's first
        // table to these thirteen rules — that is the certification phase's measurement." Before
        // this file every rule here carried one copy of one sentence, because no engine existed to
        // reach the construct-specific rows behind FS-11 §2.7 (g) case 1.
        var byCell = W2502(run).ToDictionary(
            w => w.Location?.Ref ?? string.Empty,
            w => w.Message,
            StringComparer.Ordinal);

        byCell["A1"].ShouldContain("function BAHTTEXT is outside the formatting profile");
        byCell["A2"].ShouldContain("function RAND is on the excluded-by-design list");
        byCell["A3"].ShouldContain("function INDIRECT is on the excluded-by-design list");
        byCell["A4"].ShouldContain("function OFFSET is on the excluded-by-design list");
        byCell["A5"].ShouldContain("the formula reaches an external reference");
        byCell["A8"].ShouldContain("defined name 'nosuchname' could not be evaluated");
        byCell["A10"].ShouldContain("nesting depth 65 exceeds 64");

        // Seven distinct sentences for seven rules — the property the whole fixture exists for, and
        // the one a single-cause build satisfies vacuously.
        byCell.Values.Distinct(StringComparer.Ordinal).Count().ShouldBe(byCell.Count);

        // ---- The eighth cause, which this build does NOT report. Pinned, not glossed. ----
        //
        // `input.xlsx` states NINE `expression` rules — priorities 1 to 6, 8, 10 and 13 — of which
        // eight are causes and priority 13 is the rule the profile accepts, so the phase-3f result
        // this fixture specifies is `unsupported` 8 / `rendered` 1. What runs here is 7 / 2, and
        // the rule missing from `byCell` above is priority 6 over `A6`, the README's row 6:
        //
        //     SUM($A$1:$A$3*$B$1:$B$3)>0
        //
        // FS-11 §2.7 (c) **row 4** refuses "any array formula, dynamic or legacy CSE", and §4
        // makes it one of the engine-decided rows (`ERR_REFUSED` rows 3 to 7). What the shim
        // actually observes for it is `FLAG_ARRAY_LITERAL`, which
        // `native/rendlio-recalc-shim/src/preflight.rs` sets for an `ASTNodeType::Array` node and
        // for nothing else — an inline array constant such as `{1,2;3,4}` — and `wire.rs` says in
        // as many words that this is deliberate: the flag "is NOT a claim that the CELL is a CSE
        // or dynamic-array formula, which is a property of how the cell was committed rather than
        // of the text". A `cfRule/formula` has no `f/@t="array"` to read, so row 4's stated
        // subject has no counterpart here; `SUM($A$1:$A$3*$B$1:$B$3)` carries no array constant,
        // preflight passes, and the rule evaluates and paints. `SUM` is certified, so rows 1 and 2
        // do not catch it either.
        //
        // Which of the two is wrong — row 4's wording, the shim's reading of it, or the fixture's
        // row 6 — is not decided here and is not guessable: filed as RE-1466 out of RE-1186's
        // acceptance run, evidence in the unpublished test-results note RE-1153/acceptance §3.3.
        //
        // Asserted as an absence rather than left out, because an absence is the only thing that
        // regresses silently — and **this assertion is meant to redden** the day row 4 fires: when
        // it does, move `A6` into the table above with the cause that change gives it and take the
        // two counts below to 1 and 8.
        byCell.ShouldNotContainKey(
            "A6",
            "FS-11 §2.7 (c) row 4 refuses any array formula; the shim's flag for it is an array "
            + "CONSTANT and this formula holds none, so A6 evaluates instead of refusing — see "
            + "this test's comment and RE-1466. If A6 is now refused, that gap is closed: move it "
            + "into the table above and take rendered/unsupported to 1 and 8.");

        // "the ordinary rule of CF/expression-refused rendered while its siblings refuse with their
        // reasons": the rules naming no construct this build can see as unsupported evaluate, and
        // every cell the sheet populates still claims the row-14 format. `rendered` is 2 rather
        // than the specified 1 for the reason directly above — priority 13's `$A1>1`, which is the
        // ordinary rule, plus priority 6's array-shaped formula, which is the divergence.
        Feature(run, Features.F_CF_Expression, FeatureStatus.Rendered).ShouldBe(2);
        Feature(run, Features.F_CF_Expression, FeatureStatus.Unsupported).ShouldBe(7);
        run.Painted["Refused"].Count.ShouldBe(12);
    }

    /// <summary>Every <c>W2502</c> the run recorded, in the order the report holds them.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The warnings.</returns>
    private static IReadOnlyList<ReportWarning> W2502(Run run) =>
        [.. run.Report.Warnings.Where(static w => w.Code == "W2502")];

    /// <summary>How many occurrences a feature has at one status.</summary>
    /// <param name="run">The run.</param>
    /// <param name="id">The feature id.</param>
    /// <param name="status">The status.</param>
    /// <returns>The count, or zero where the pair has no row.</returns>
    private static int Feature(Run run, string id, FeatureStatus status) =>
        run.Report.Features
            .Where(entry => entry.Id == id && entry.Status == status)
            .Sum(static entry => entry.Count);

    /// <summary>
    /// Drives one <c>spec/fixtures/CF/</c> workbook the way a wired host would: FS-00 §3 stages 1–2
    /// through <see cref="WorkbookLoading.Load"/>, one FS-11 §2.7 evaluation over a real engine, and
    /// FS-04 §3's walk per sheet.
    /// </summary>
    /// <param name="fixture">The directory name under <c>spec/fixtures/CF/</c>.</param>
    /// <returns>The run.</returns>
    private static Run Of(string fixture)
    {
        // Fails rather than skips, which is this lane's contract and this project's whole reason to
        // be outside rendlio.sln.
        NativeShim.Require();

        string path = Path.Combine(
            NativeShim.RepoRoot, "spec", "fixtures", "CF", fixture, "input.xlsx");
        File.Exists(path).ShouldBeTrue(path + " is missing");

        var builder = new ReportBuilder(EngineWarnings.Messages);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(File.ReadAllBytes(path), writable: false);
        using var package = GuardedPackage.Open(bytes, governor);

        LoadedWorkbook loaded = WorkbookLoading.Load(package, governor, builder);
        WorkbookModel workbook = loaded.Workbook;

        // The factory the shipped hosts do not pass. EvalOptions carry the run's reference date, so
        // TODAY() inside a rule is bound to 2026-09-11 and to no clock (FS-11 §2.7 (d)).
        using var expressions = RecalcCfExpressionEvaluator.Create(
            workbook,
            NativeShim.ReferenceDate,
            governor,
            () => NativeShim.Engine(workbook.DateSystem));

        var context = new CfEvaluationContext(NativeShim.ReferenceDate, workbook.DateSystem);
        Dictionary<string, IReadOnlyList<string>> painted = [];

        foreach (Sheet sheet in workbook.Sheets)
        {
            var evaluator = CfEvaluator.Create(
                sheet, loaded.Styles, builder, context, ResourceLimits.Defaults, null, expressions);

            SortedSet<CellRef> claimed = new(CellOrder.Instance);
            foreach (CfRule rule in evaluator.Rules)
            {
                foreach (CellRange area in rule.Ranges)
                {
                    for (int row = area.From.Row1; row <= area.To.Row1; row++)
                    {
                        for (int column = area.From.Col1; column <= area.To.Col1; column++)
                        {
                            var at = new CellRef(row, column);
                            if (!evaluator.Evaluate(at).IsEmpty)
                            {
                                claimed.Add(at);
                            }
                        }
                    }
                }
            }

            painted[sheet.Name] = [.. claimed.Select(static cell => cell.ToA1())];
        }

        // Diagnose, so FS-09 §3's convert-mode filter does not drop the `rendered` rows that are
        // most of what this file asserts — the same envelope choice CfRun makes, for the same
        // reason. Every other field is a placeholder: nothing here reads the envelope.
        CompatibilityReport report = builder.Build(new ReportEnvelope(
            new Rendlio.Report.EngineInfo("0.0.0", "1970-01-01"),
            new InputInfo(new string('0', 64), 0, "input.xlsx"),
            new JsonObject { ["deterministic"] = true },
            ReportMode.Diagnose,
            PageCount: 0,
            new FormulaReport(0, 0, RecalcMode.Off, null),
            Timings.Zero,
            TerminalCondition.None));

        return new Run(report, painted, expressions.ExpressionEvaluator);
    }

    /// <summary>Row-then-column order, so a painted set reads down the sheet.</summary>
    private sealed class CellOrder : IComparer<CellRef>
    {
        /// <summary>The one instance.</summary>
        internal static CellOrder Instance { get; } = new();

        /// <inheritdoc />
        public int Compare(CellRef x, CellRef y)
        {
            int rows = x.Row1.CompareTo(y.Row1);
            return rows != 0 ? rows : x.Col1.CompareTo(y.Col1);
        }
    }
}
