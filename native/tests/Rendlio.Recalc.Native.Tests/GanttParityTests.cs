using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// <b>The first parity measurement against Excel-saved truth.</b> Every value the real engine
/// computes for <c>spec/fixtures/CF/expression-gantt</c>'s three <c>expression</c> rules is
/// compared, cell by cell, with the <c>TRUE</c>/<c>FALSE</c> desktop Excel itself computed and
/// saved into that workbook's helper blocks.
/// </summary>
/// <remarks>
/// <para><b>What makes it truth rather than a second opinion.</b> The fixture was authored in
/// desktop Excel and carries, beside the data, the same three formula texts entered as ordinary
/// cell formulas and filled from each block's top-left cell — so the shift from one helper cell to
/// the next is <em>Excel's own</em> relative-reference rule, which is the Δ FS-04 §5.1 states, and
/// the saved package holds Excel's computed result in the <c>v</c> of every one of them. Rendlio
/// only reads them (FS-11 §2.1). Nothing in this file re-derives what the answer ought to be.</para>
/// <para><b>What it is not.</b> Excel's <em>rendering</em> of the highlights is not measured here
/// and is not in this tree; the fixture's README says so and the oracle rig it names is a separate
/// commission. This is a statement about which cells the three conditions are true for — the
/// question Excel has already answered in these bytes — reached through the shim rather than
/// through the fixture's own reader.</para>
/// <para>The blocks, from the fixture's README: <c>Z2:AS13</c> is the today rule, <c>AU2:BN13</c>
/// the weekend rule and <c>BP2:CI13</c> the bar rule, each covering the same <c>D2:W13</c> the
/// rules do.</para>
/// </remarks>
public sealed class GanttParityTests
{
    private const string Fixture = "spec/fixtures/CF/expression-gantt/input.xlsx";

    /// <summary>The covered range's first and last row (FS-04 §5.1's <c>sqref</c> is D2:W13).</summary>
    private const int FirstRow = 2;

    private const int LastRow = 13;

    /// <summary>The covered range's first and last column — D through W.</summary>
    private const int FirstColumn = 4;

    private const int LastColumn = 23;

    /// <summary>
    /// The three rules, each with the helper block that holds Excel's own answer for it.
    /// </summary>
    /// <param name="Formula">The <c>cfRule/formula</c> text, verbatim as the fixture stores it.</param>
    /// <param name="HelperOffset">
    /// How far right of the covered column the helper block's matching column sits.
    /// </param>
    /// <param name="What">What the rule is, for a failure message.</param>
    public sealed record Rule(string Formula, int HelperOffset, string What);

    /// <summary>The three rules the fixture's README tabulates, in priority order.</summary>
    public static TheoryData<Rule> Rules =>
    [
        new Rule("D$1=today", 26 - FirstColumn, "the today rule (Z2:AS13)"),
        new Rule("WEEKDAY(D$1,2)>5", 47 - FirstColumn, "the weekend rule (AU2:BN13)"),
        new Rule("AND(D$1>=$B2,D$1<$B2+$C2)", 68 - FirstColumn, "the bar rule (BP2:CI13)"),
    ];

    [Theory]
    [MemberData(nameof(Rules))]
    public void The_engine_answers_what_Excel_saved_for_every_covered_cell(Rule rule)
    {
        WorkbookModel model = Gantt();
        Dictionary<CellRef, CellValue> saved = Cells(model.Sheets[0]);

        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(model, CancellationToken.None);

        // FS-04 §5.1's origin: the top-left cell of the ranges in `sqref`, which for all
        // three of these rules is D2. Every cell below is a Δ from it, applied INSIDE the shim to
        // the references the engine parsed (FS-11 §4 rule 2).
        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(FirstRow, FirstColumn), rule.Formula);

        prepared.Refusal.ShouldBeNull(
            rule.What + " was refused: " + (prepared.Refusal?.Reason ?? string.Empty));

        List<CellRef> covered = [];
        for (int row = FirstRow; row <= LastRow; row++)
        {
            for (int column = FirstColumn; column <= LastColumn; column++)
            {
                covered.Add(new CellRef(row, column));
            }
        }

        covered.Count.ShouldBe((LastRow - FirstRow + 1) * (LastColumn - FirstColumn + 1));

        IReadOnlyList<EngineValue> answered = engine.EvaluateExpressions(
            workbook, prepared, covered, NativeShim.Options(), CancellationToken.None);

        answered.Count.ShouldBe(covered.Count);

        List<string> disagreements = [];
        int compared = 0;
        for (int at = 0; at < covered.Count; at++)
        {
            CellRef cell = covered[at];
            CellRef helper = new(cell.Row1, cell.Col1 + rule.HelperOffset);

            saved.TryGetValue(helper, out CellValue? excel).ShouldBeTrue(
                "the fixture's helper block has no cell at " + helper.ToA1()
                + " for " + rule.What + "; the block's shape is the README's");

            bool truth = excel switch
            {
                CellValue.Boolean saw => saw.Value,
                _ => throw new InvalidOperationException(
                    "the helper cell " + helper.ToA1() + " holds " + excel?.GetType().Name
                    + " where Excel saved a boolean"),
            };

            compared++;
            EngineValue value = answered[at];
            if (value.Kind != EngineValueKind.Boolean || value.Boolean != truth)
            {
                disagreements.Add(
                    cell.ToA1() + ": Excel saved " + truth.ToString(CultureInfo.InvariantCulture)
                    + " at " + helper.ToA1() + ", the engine answered "
                    + value.Kind.ToString() + "/" + value.Boolean.ToString(CultureInfo.InvariantCulture));
            }
        }

        // The control. A comparison loop that found no helper cells would report no disagreement
        // and pass, which is the one way this measurement could be vacuous.
        compared.ShouldBe(covered.Count);

        string report = string.Join("; ", disagreements);
        report.ShouldBeEmpty(rule.What + " disagreed with Excel's saved values");
    }

    [Fact]
    public void The_today_rule_resolves_the_workbooks_own_defined_name()
    {
        WorkbookModel model = Gantt();

        // `today` is a defined name whose TEXT is `TODAY()` — the fixture's README makes that its
        // point. The shim cannot register a formula-valued name as a formula, so it evaluates the
        // text once against the frozen clock and registers the result as a literal (ADR-019
        // decision 4). What that costs, if it ever stopped working, is the today rule being refused
        // as an unresolvable name — so the resolution is asserted rather than assumed by the
        // parity row above.
        model.DefinedNames.ShouldContain(
            name => string.Equals(name.Name, "today", StringComparison.OrdinalIgnoreCase));

        using NativeRecalcEngine engine = NativeShim.Engine();
        using IWorkbookHandle workbook = engine.LoadWorkbook(model, CancellationToken.None);

        PreparedExpression prepared =
            engine.PrepareExpression(workbook, 0, new CellRef(FirstRow, FirstColumn), "D$1=today");

        prepared.Refusal.ShouldBeNull();

        // And it is bound to the run's reference date rather than to any clock: the header day
        // that equals 2026-09-11 is the only one the rule is true at.
        IReadOnlyList<EngineValue> answered = engine.EvaluateExpressions(
            workbook,
            prepared,
            [.. Enumerable.Range(FirstColumn, LastColumn - FirstColumn + 1)
                .Select(column => new CellRef(FirstRow, column))],
            NativeShim.Options(),
            CancellationToken.None);

        answered.Count(static value => value.Kind == EngineValueKind.Boolean && value.Boolean)
            .ShouldBe(1, "the twenty-day header holds exactly one 2026-09-11");
    }

    /// <summary>Every cell the sheet carries, by address.</summary>
    /// <param name="sheet">The parsed sheet.</param>
    /// <returns>The map.</returns>
    private static Dictionary<CellRef, CellValue> Cells(Sheet sheet)
    {
        Dictionary<CellRef, CellValue> cells = [];
        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                cells[cell.Ref] = cell.Value;
            }
        }

        return cells;
    }

    /// <summary>
    /// The committed fixture, read through the ordinary FS-01 parse — the same reader every
    /// conversion uses, not a second one written for this test.
    /// </summary>
    /// <returns>The model, with the one sheet's cells.</returns>
    private static WorkbookModel Gantt()
    {
        string path = Path.Combine(
            NativeShim.RepoRoot, Fixture.Replace('/', Path.DirectorySeparatorChar));

        File.Exists(path).ShouldBeTrue(Fixture + " is missing");

        var report = new ReportBuilder(NativeShim.Messages);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(File.ReadAllBytes(path), writable: false);
        using var package = GuardedPackage.Open(bytes, governor);

        var graph = OpcPartGraph.Build(package, governor, report);
        WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, report);
        WorkbookModel workbook = read.Workbook;
        ResolvedTheme theme = ThemeReader.Read(package, graph, governor, report, read.DefaultThemeVersion);

        var strings = new RichTextReader(report, theme, IndexedPalette.Default);
        IReadOnlyList<RichText> shared = SharedStringReader.Read(package, graph, governor, report, strings);

        Sheet declared = workbook.Sheets.ToList().ShouldHaveSingleItem();
        OpcPart part = graph.OfRole(PartRole.Worksheet)
            .Select(static entry => entry.Part)
            .OfType<OpcPart>()
            .ToList()
            .ShouldHaveSingleItem();

        Sheet sheet = WorksheetReader.Read(
            package,
            graph,
            governor,
            report,
            UsedRangeBudget.For(ResourceLimits.Defaults),
            declared,
            part,
            theme,
            palette: null,
            shared,
            strings,
            workbook.DateSystem);

        // The fixture declares no `date1904`, so it is the 1900 system — read off the model rather
        // than assumed, because a 1904 workbook would shift every serial by 1,462 days.
        workbook.DateSystem.ShouldBe(DateSystem.Date1900);

        return workbook with { Sheets = [sheet] };
    }
}
