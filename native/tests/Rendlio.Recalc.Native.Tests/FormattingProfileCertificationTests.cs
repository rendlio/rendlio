using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// <b>The certification measurement FS-11 §6 rule 1 requires of the <c>formatting</c> scope</b>, run
/// function by function against the values desktop Excel itself computed and saved.
/// </summary>
/// <remarks>
/// <para><b>The oracle.</b> §6 rule 1 gives this scope an oracle of its own — Excel-SAVED CACHED
/// VALUES — and says why: it "settles the <em>value</em> an expression evaluates to, which is the
/// whole of what §2.7 consumes, and it is available today where the [FS-13] rig is commissioned and
/// not yet delivered". Each <c>spec/fixtures/REC/format-eval-certify-*</c> workbook was authored in
/// desktop Excel by <c>tools/oracle-probe/fs11-format-eval-certify.ps1</c>, and every row states its
/// expression twice: once in column E as an ordinary CELL FORMULA, whose saved <c>v</c> is Excel's
/// answer, and once in column F as a STRING. Nothing in this file re-derives what an answer ought
/// to be.</para>
/// <para><b>Why the text is repeated rather than read back out of <c>f</c>.</b> FS-11 §2.4
/// tokenises formula text for DETECTION only; reading an <c>f</c> element in order to REPLAY it
/// through the engine would be evaluation-by-Rendlio if engine code did it (§1 constraint 1). It is
/// done here, in a test, out of a column the fixture states — and engine code still never reads a
/// fixture.</para>
/// <para><b>What column H buys.</b> Every row declares a <c>verdict</c>, and
/// <see cref="Every_row_agrees_with_Excel_exactly_where_the_fixture_says_it_does"/> asserts the
/// MEASURED agreement equals it from both sides: a <c>certified</c> row that regresses is red, and
/// so is a <c>not-certified</c> row the engine learns to answer — which is what keeps the
/// "not certified" section of the unpublished discovery note RE-1153-certification from going
/// quietly stale. The column is written from a measurement by the driver's second <c>author</c>
/// pass, never from a guess.</para>
/// <para><b>This assembly is the native lane</b> (CONTRIBUTING.md, "Build &amp; test"): it is outside
/// <c>rendlio.sln</c>, has no row in <c>spec/test-assemblies.json</c>, and the one command that
/// runs it is <c>dotnet test native/native.sln</c> after
/// <c>pwsh -File tools/recalc-shim/build.ps1</c>. A green solution-wide run says nothing about the
/// assertions below.</para>
/// </remarks>
public sealed class FormattingProfileCertificationTests
{
    /// <summary>The first row under the header, and the column the expression sits in.</summary>
    private const int FirstRow = 2;

    /// <summary>Column E — the helper cell holding Excel's own answer, and the evaluation origin.</summary>
    private const int ExcelColumn = 5;

    /// <summary>Column F — <c>formulaText</c>, the string the engine is handed.</summary>
    private const int TextColumn = 6;

    /// <summary>Column G — the functions the row certifies, comma-separated; empty for an operator.</summary>
    private const int FunctionsColumn = 7;

    /// <summary>Column H — the row's measured verdict.</summary>
    private const int VerdictColumn = 8;

    /// <summary>Column I — what the row is for, quoted into a failure message.</summary>
    private const int NoteColumn = 9;

    private const string Certified = "certified";

    private const string NotCertified = "not-certified";

    /// <summary>
    /// The functions the Gantt fixture's four <c>expression</c> rules name between them — the
    /// control <see cref="The_gantt_templates_expression_rules_pass_the_published_profile"/> checks
    /// the engine actually reported, so that test cannot pass over an empty set.
    /// </summary>
    private static readonly string[] GanttFunctions = ["AND", "WEEKDAY"];

    /// <summary>
    /// The seven committed workbooks, six families and the 1904 date variant. The array rather than
    /// the <see cref="TheoryData{T}"/> is the list the two whole-tree facts walk: a
    /// <c>TheoryData</c> enumerates as rows of <c>object</c>, which is right for xunit and wrong for
    /// a <c>foreach</c>.
    /// </summary>
    private static readonly string[] All =
    [
        "spec/fixtures/REC/format-eval-certify-logical/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-math/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-date/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-date/input-1904.xlsx",
        "spec/fixtures/REC/format-eval-certify-text/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-lookup/input.xlsx",
        "spec/fixtures/REC/format-eval-certify-operators/input.xlsx",
    ];

    /// <summary>The same seven, as xunit's theory rows.</summary>
    public static TheoryData<string> Fixtures => [.. All];

    /// <summary>One certification row, as the fixture states it and as the engine answered it.</summary>
    /// <param name="Fixture">The workbook the row came from.</param>
    /// <param name="Number">The 1-based sheet row.</param>
    /// <param name="Text">Column F — the expression handed to the engine.</param>
    /// <param name="Functions">Column G, split; empty for a row certifying an operator.</param>
    /// <param name="Verdict">Column H — what the fixture says the measurement finds.</param>
    /// <param name="Note">Column I.</param>
    /// <param name="Excel">The cached value Excel saved in column E.</param>
    /// <param name="Agreed">Whether the engine reproduced <paramref name="Excel"/> exactly.</param>
    /// <param name="Engine">What the engine answered, or why it could not — for a message.</param>
    /// <param name="Reported">
    /// The function identifiers <c>PrepareExpression</c> reported, which is what FS-11 §2.7 (c)
    /// row 1 checks against the published scope at run time.
    /// </param>
    public sealed record Measured(
        string Fixture,
        int Number,
        string Text,
        IReadOnlyList<string> Functions,
        string Verdict,
        string Note,
        CellValue Excel,
        bool Agreed,
        string Engine,
        IReadOnlyList<string> Reported);

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_row_agrees_with_Excel_exactly_where_the_fixture_says_it_does(string fixture)
    {
        List<Measured> rows = Measure(fixture);

        // The control. A walk that found no rows would report no disagreement and pass, which is
        // the one way this measurement could be vacuous.
        rows.Count.ShouldBeGreaterThan(10, fixture + " carries no certification rows");

        List<string> wrong = [];
        foreach (Measured row in rows)
        {
            row.Verdict.ShouldBeOneOf(Certified, NotCertified);

            bool expected = row.Verdict == Certified;
            if (row.Agreed == expected)
            {
                continue;
            }

            wrong.Add(
                "row " + row.Number.ToString(CultureInfo.InvariantCulture)
                + " (" + row.Text + " — " + row.Note + ") is declared " + row.Verdict
                + " but the engine " + (row.Agreed ? "REPRODUCED" : "did NOT reproduce")
                + " what Excel saved: Excel " + Describe(row.Excel) + ", engine " + row.Engine);
        }

        string report = string.Join("\n  ", wrong);
        report.ShouldBeEmpty(
            fixture + ": the verdict column and the measurement disagree. A `certified` row that "
            + "stopped agreeing is a regression; a `not-certified` row that started agreeing is a "
            + "promotion owed to spec/recalc-profile-v1.yaml and to "
            + "the unpublished discovery note RE-1153-certification.\n  " + report);
    }

    [Fact]
    public void The_published_formatting_scope_is_exactly_the_functions_a_passing_row_certifies()
    {
        // Measured, not declared: the set is built from the rows the engine ACTUALLY reproduced,
        // which is FS-11 §6 rule 1's "a function enters a scope only with at least one
        // certification fixture" read as an equality rather than as a lower bound. A function
        // nobody certified cannot be in the published promise, and one that several rows certify
        // is in it once.
        SortedSet<string> passing = new(StringComparer.OrdinalIgnoreCase);
        foreach (string fixture in All)
        {
            foreach (Measured row in Measure(fixture).Where(static row => row.Agreed))
            {
                foreach (string function in row.Functions)
                {
                    passing.Add(function);
                }
            }
        }

        passing.ShouldNotBeEmpty("no row in any fixture reproduced what Excel saved");

        IReadOnlySet<string> published =
            RecalcProfile.Published.FunctionsInScope(RecalcProfile.FormattingScope);

        string[] uncertified = [.. published.Where(name => !passing.Contains(name)).Order(StringComparer.Ordinal)];
        string[] unpublished = [.. passing.Where(name => !published.Contains(name)).Order(StringComparer.Ordinal)];

        string.Join(", ", uncertified).ShouldBeEmpty(
            "spec/recalc-profile-v1.yaml publishes functions no passing certification row covers. "
            + "FS-11 §6 rule 1: a function enters a scope only with at least one certification "
            + "fixture, so these are promises the build cannot keep");

        string.Join(", ", unpublished).ShouldBeEmpty(
            "these functions have a passing certification row and are NOT published, so FS-11 "
            + "§2.7 (c) row 1 refuses every rule that names one while the fixture says the engine "
            + "gets it right. Add them to spec/recalc-profile-v1.yaml's scopes.formatting");
    }

    [Fact]
    public void The_engine_registry_is_a_superset_of_the_published_formatting_scope()
    {
        // FS-11 §4's superset rule, measured against the live registry rather than against a list.
        // One-way on purpose: the engine supporting more than the published promise is the expected
        // state; the published promise naming something the engine cannot evaluate is not.
        using NativeRecalcEngine engine = NativeShim.Engine();

        IReadOnlyList<string> missing = RecalcProfile.Published.FunctionsMissingFrom(
            engine.SupportedFunctions(), RecalcProfile.FormattingScope);

        string.Join(", ", missing).ShouldBeEmpty(
            "the published formatting scope names functions "
            + engine.Info.Name + " " + engine.Info.Version + " has not registered");
    }

    [Fact]
    public void Every_certified_row_reports_only_functions_the_published_scope_names()
    {
        // The preflight rehearsal, and the reason it is a test of its own: FS-11 §2.7 (c) row 1
        // refuses a rule against the identifiers `PrepareExpression` REPORTED, not against the
        // identifiers a human would have spelled. A certified row whose reported names are not all
        // published would be refused at run time by the very promise it certified — a published
        // scope that cannot be reached is worse than an empty one, because it reads as a capability.
        List<string> unreachable = [];
        IReadOnlySet<string> published =
            RecalcProfile.Published.FunctionsInScope(RecalcProfile.FormattingScope);

        foreach (string fixture in All)
        {
            foreach (Measured row in Measure(fixture).Where(static row => row.Agreed && row.Functions.Count > 0))
            {
                string[] outside = [.. row.Reported.Where(name => !published.Contains(name))];
                if (outside.Length == 0)
                {
                    continue;
                }

                unreachable.Add(
                    fixture + " row " + row.Number.ToString(CultureInfo.InvariantCulture)
                    + " (" + row.Text + ") reports " + string.Join("/", outside));
            }
        }

        string.Join("\n  ", unreachable).ShouldBeEmpty(
            "these certified rows name functions the published scope does not, so §2.7 (c) row 1 "
            + "would refuse the rule at run time");
    }

    [Fact]
    public void The_gantt_templates_expression_rules_pass_the_published_profile()
    {
        // The programme's own acceptance criterion for this phase, asserted rather than inferred:
        // "the Gantt fixture's expression rules prepare without a profile refusal". A scope that
        // certified sixty-four functions and still refused the template the whole programme is for
        // would be a measurement nobody could use, and nothing above would have caught it — the
        // fixtures certify FUNCTIONS, and a rule is refused for the union of what it names.
        //
        // The formulas are spec/fixtures/CF/expression-gantt's FOUR, verbatim, each paired with its
        // own origin — FS-04 §5.1's top-left cell of the FIRST range in that rule's `sqref`. Three
        // of them are one `conditionalFormatting` over `D2:W13` and anchor at D2; the fourth is a
        // SECOND element, priority 4, `D15=1` over the two-area `D15:W15 D17:W17`, and anchors at
        // D15 — which is FS-04 Open 42's documented fallback and the reason the fixture carries a
        // multi-area rule at all. The inventory to match is the fixture README's own: four rows in
        // its rule table and `W2502 ×4`, one per `expression` rule.
        //
        // GanttParityTests owns what they EVALUATE to; this owns whether FS-11 §2.7 (c) row 1 lets
        // them run at all, which is a question about spec/recalc-profile-v1.yaml and belongs here.
        (string Formula, CellRef Origin)[] rules =
        [
            ("D$1=today", new CellRef(2, 4)),
            ("WEEKDAY(D$1,2)>5", new CellRef(2, 4)),
            ("AND(D$1>=$B2,D$1<$B2+$C2)", new CellRef(2, 4)),
            ("D15=1", new CellRef(15, 4)),
        ];

        IReadOnlySet<string> published =
            RecalcProfile.Published.FunctionsInScope(RecalcProfile.FormattingScope);

        WorkbookModel model = NativeShim.Read("spec/fixtures/CF/expression-gantt/input.xlsx");
        using NativeRecalcEngine engine = NativeShim.Engine(model.DateSystem);
        using IWorkbookHandle workbook = engine.LoadWorkbook(model, CancellationToken.None);

        List<string> refused = [];
        HashSet<string> reported = new(StringComparer.Ordinal);
        foreach ((string formula, CellRef origin) in rules)
        {
            PreparedExpression prepared = engine.PrepareExpression(workbook, 0, origin, formula);

            if (prepared.Refusal is not null)
            {
                refused.Add(formula + ": the engine refused it — " + prepared.Refusal.Reason);
                continue;
            }

            reported.UnionWith(prepared.Functions);

            string[] outside = [.. prepared.Functions.Where(name => !published.Contains(name))];
            if (outside.Length > 0)
            {
                refused.Add(
                    formula + ": " + string.Join("/", outside) + " outside the formatting scope");
            }
        }

        string.Join("; ", refused).ShouldBeEmpty(
            "every function the Vertex42 Simple Gantt's expression rules name has to be in the "
            + "published formatting scope, or phase 3f's template acceptance cannot run: §2.7 (c) "
            + "row 1 refuses the rule and the template renders with no highlights at all");

        // The control, and it is not a hypothetical one. Everything above is quantified over the
        // functions the engine REPORTS, so an engine that reported none would satisfy all of it
        // against an empty scopes.formatting and measure nothing at all. FS-11 OPEN-20 records that
        // exact state MEASURED: handed `WEEKDAY(D$1,2)>5` without a leading `=`, PrepareExpression
        // "prepared with no refusal, reported no functions at all and evaluated to the characters
        // WEEKDAY(D$1,2)>5". NativeRecalcEngine.AsFormula normalising the `=` is the whole of what
        // keeps that from being true here, and it is one line away from not being.
        //
        // Two of the four rules name a function between them; `D$1=today` names a defined NAME and
        // `D15=1` names nothing, so the control is a union over the four rather than a per-rule
        // count — asserting each rule reports something would assert a falsehood about two of them.
        string[] unreported =
            [.. GanttFunctions.Where(name => !reported.Contains(name))];

        string sawInstead = reported.Count == 0
            ? "NOTHING"
            : string.Join("/", reported.Order(StringComparer.Ordinal));

        string.Join("/", unreported).ShouldBeEmpty(
            "the Gantt's rules name " + string.Join(" and ", GanttFunctions)
            + " and the engine reported " + sawInstead
            + ", so the assertion above passed over an empty set rather than over this template's "
            + "functions — FS-11 OPEN-20's measured vacuity");
    }

    /// <summary>
    /// Runs one fixture's every row through the real engine and pairs each answer with the value
    /// Excel saved.
    /// </summary>
    /// <param name="fixture">The repo-relative workbook path.</param>
    /// <returns>One record per certification row, in sheet order.</returns>
    private static List<Measured> Measure(string fixture)
    {
        WorkbookModel model = NativeShim.Read(fixture);
        Dictionary<CellRef, CellValue> cells = NativeShim.Cells(model.Sheets[0]);

        // The engine's frozen parameters carry the WORKBOOK's date system, which is what makes the
        // 1904 variant a different measurement rather than the same one off by 1,462 days.
        using NativeRecalcEngine engine = NativeShim.Engine(model.DateSystem);
        using IWorkbookHandle workbook = engine.LoadWorkbook(model, CancellationToken.None);
        EvalOptions options = NativeShim.Options(model.DateSystem);

        List<Measured> rows = [];
        for (int number = FirstRow; ; number++)
        {
            if (!cells.TryGetValue(new CellRef(number, TextColumn), out CellValue? text)
                || text is not CellValue.Text formulaText)
            {
                break;
            }

            CellRef origin = new(number, ExcelColumn);
            CellValue excel = cells.TryGetValue(origin, out CellValue? saved) ? saved : new CellValue.Blank();
            string expression = Plain(formulaText);

            (bool agreed, string engineSaid, IReadOnlyList<string> reported) =
                Answer(engine, workbook, options, origin, expression, excel);

            rows.Add(new Measured(
                fixture,
                number,
                expression,
                Split(cells, number, FunctionsColumn),
                Read(cells, number, VerdictColumn),
                Read(cells, number, NoteColumn),
                excel,
                agreed,
                engineSaid,
                reported));
        }

        return rows;
    }

    /// <summary>
    /// Prepares one expression at its row's origin, evaluates it there, and compares.
    /// </summary>
    /// <param name="engine">The live engine.</param>
    /// <param name="workbook">The loaded values-only snapshot.</param>
    /// <param name="options">The run's frozen parameters.</param>
    /// <param name="origin">The helper cell, which is where Excel evaluated it too.</param>
    /// <param name="expression">Column F's text.</param>
    /// <param name="excel">The value Excel saved at <paramref name="origin"/>.</param>
    /// <returns>Whether the two agree, what the engine said, and the functions it reported.</returns>
    private static (bool Agreed, string Engine, IReadOnlyList<string> Reported) Answer(
        NativeRecalcEngine engine,
        IWorkbookHandle workbook,
        EvalOptions options,
        CellRef origin,
        string expression,
        CellValue excel)
    {
        PreparedExpression prepared;
        try
        {
            prepared = engine.PrepareExpression(workbook, 0, origin, expression);
        }
        catch (RecalcEngineException fault)
        {
            // A fault is not a refusal (§5.2 separates the two before §4 delivers either), and for
            // a certification it is neither: it is a row the engine cannot answer, which is exactly
            // what `not-certified` records.
            return (false, "faulted preparing it: " + fault.Message, []);
        }

        if (prepared.Refusal is not null)
        {
            return (false, "refused it: " + prepared.Refusal.Reason, []);
        }

        IReadOnlyList<EngineValue> answered;
        try
        {
            answered = engine.EvaluateExpressions(
                workbook, prepared, [origin], options, CancellationToken.None);
        }
        catch (RecalcEngineException fault)
        {
            return (false, "faulted evaluating it: " + fault.Message, prepared.Functions);
        }

        if (answered.Count != 1)
        {
            return (
                false,
                "answered " + answered.Count.ToString(CultureInfo.InvariantCulture) + " values for one cell",
                prepared.Functions);
        }

        EngineValue value = answered[0];
        return (Agrees(excel, value), Describe(value), prepared.Functions);
    }

    /// <summary>
    /// Whether the engine's value IS the one Excel saved — FS-11 §7 step 3's rule, applied per row.
    /// </summary>
    /// <param name="excel">Excel's cached value.</param>
    /// <param name="value">The engine's answer.</param>
    /// <returns><see langword="true"/> when they are the same value.</returns>
    /// <remarks>
    /// Numbers are compared <b>bit for bit</b>. Any tolerance at all is FS-11 <b>OPEN-9</b>'s open
    /// question — the formatting scope's own tolerance row, whose first sentence exists to stop
    /// this being cited to OPEN-2: OPEN-2 asks the same question of the sub-gate oracle, whose
    /// comparand is a value Excel computed <em>live on the rig</em>, "and a tolerance measured on
    /// one is not evidence about the other". Bit-identical is OPEN-9's own documented fallback, and
    /// a function that needs a tolerance is NOT certified by this fixture — which is why the
    /// comparison is on the bits rather than on a printed decimal, and why the two ROUNDUP rows of
    /// the math family, whose saved values are <c>2.3499999999999996</c>, are the rows that would
    /// catch a tolerance being introduced quietly. Text, booleans and errors compare exactly, which
    /// is the same rule §7 step 3 states for the strict-v1 corpus.
    /// </remarks>
    private static bool Agrees(CellValue excel, EngineValue value) => (excel, value.Kind) switch
    {
        (CellValue.Number number, EngineValueKind.Number) =>
            BitConverter.DoubleToInt64Bits(number.Value) == BitConverter.DoubleToInt64Bits(value.Number),
        (CellValue.Text text, EngineValueKind.Text) =>
            string.Equals(Plain(text), value.Text, StringComparison.Ordinal),
        (CellValue.Boolean boolean, EngineValueKind.Boolean) => boolean.Value == value.Boolean,
        (CellValue.Error error, EngineValueKind.Error) => error.Value == value.Error,
        (CellValue.Blank, EngineValueKind.Empty) => true,
        _ => false,
    };

    private static string Describe(CellValue value) => value switch
    {
        CellValue.Number number => "the number " + number.Value.ToString("R", CultureInfo.InvariantCulture),
        CellValue.Text text => "the text \"" + Plain(text) + "\"",
        CellValue.Boolean boolean => "the boolean " + (boolean.Value ? "TRUE" : "FALSE"),
        CellValue.Error error => "the error " + error.Value,
        CellValue.Blank => "a blank",
        _ => value.GetType().Name,
    };

    private static string Describe(EngineValue value) => value.Kind switch
    {
        EngineValueKind.Number => "the number " + value.Number.ToString("R", CultureInfo.InvariantCulture),
        EngineValueKind.Text => "the text \"" + value.Text + "\"",
        EngineValueKind.Boolean => "the boolean " + (value.Boolean ? "TRUE" : "FALSE"),
        EngineValueKind.Error => "the error " + value.Error,
        _ => "nothing",
    };

    private static string Plain(CellValue.Text text) =>
        string.Concat(text.Value.Runs.Select(static run => run.Text));

    private static string Read(Dictionary<CellRef, CellValue> cells, int row, int column) =>
        cells.TryGetValue(new CellRef(row, column), out CellValue? value) && value is CellValue.Text text
            ? Plain(text)
            : string.Empty;

    private static IReadOnlyList<string> Split(
        Dictionary<CellRef, CellValue> cells, int row, int column)
    {
        string names = Read(cells, row, column);
        return names.Length == 0
            ? []
            : [.. names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }
}
