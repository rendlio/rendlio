using System.Collections;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// What FS-04 §4's statistics <em>cost</em>: which cells the walk reads, and how often a sheet's
/// used range is derived when its rules ask for their own numbers.
/// </summary>
/// <remarks>
/// <para>None of this is visible in an answer — a walk over the whole sheet per rule gives the same
/// min, mean and percentile as one bounded by the rule's ranges — so the extent of the walk is
/// asserted directly, through a sheet whose row list and cell lists count the reads made of them.
/// Without that, "bounded" is a property of the current loop rather than a fact the suite holds, and
/// the next child to touch this file could quietly restore the sheet-per-rule shape.</para>
/// <para><b>The file this is about.</b> §8 admits 65 536 rules per sheet and caps one rule's domain
/// at four million cells, and the two caps do not compose: a sheet of four million cells carrying
/// 65 536 rules of <c>@sqref="A1"</c> passes every cap §8 states while a walk of the sheet per rule
/// would visit 2.6 × 10¹¹ cells. So the bound is not a tuning choice — it is what makes §8's caps
/// mean what they say.</para>
/// </remarks>
public sealed class CfStatisticsWalkTests
{
    /// <summary>Rows of the measuring sheet. Large enough that a full walk is unmistakable.</summary>
    private const int Rows = 200;

    /// <summary>Columns of the measuring sheet, every one of them holding a number.</summary>
    private const int Columns = 20;

    /// <summary>
    /// A real style table, which <see cref="CfEvaluator.Create"/> needs and none of this exercises —
    /// read once, because the sheets here are built rather than parsed.
    /// </summary>
    private static readonly StyleTable Styles = CfRun.Of(CfFixtureNames.PriorityStop).Styles;

    [Fact]
    public void The_walk_starts_and_stops_at_the_rows_and_columns_the_range_union_spans()
    {
        // C100:E101 is six cells of a four-thousand-cell sheet. The rows before and after it, and
        // the columns to either side of it, hold numbers that would move every member if they were
        // read — so this bound is the difference between reading six cells and reading four
        // thousand, for the same answer.
        var counted = Counted.Of(Tall());
        var domain = new CfDomain(counted.Sheet);

        // The used range is a fact about the sheet, derived once and measured in its own test below;
        // what is being counted here is the walk that follows it.
        domain.UsedRange.ShouldNotBeNull();
        counted.Forget();

        CfRangeStatistics narrow = domain.StatisticsFor([CfSheet.Range("C100", "E101")]);

        narrow.Count.ShouldBe(6);
        counted.RowReads.ShouldBeLessThan(Rows / 4);
        counted.CellReads.ShouldBeLessThan(Columns * 4);

        // And the control on the other side: a rule that really does cover the sheet reads it. A
        // counter that stayed near zero here would make every bound above vacuous.
        counted.Forget();
        CfRangeStatistics whole = domain.StatisticsFor([CfSheet.Range("A1", "T200")]);

        whole.Count.ShouldBe(Rows * Columns);
        counted.RowReads.ShouldBeGreaterThanOrEqualTo(Rows);
        counted.CellReads.ShouldBeGreaterThanOrEqualTo(Rows * Columns);
    }

    [Fact]
    public void A_rules_domain_size_is_metered_without_reading_the_cells_it_counts()
    {
        // §8 caps "cells in one rule's statistics domain", and a cap the walk computes cannot guard
        // the walk. CellsFor answers from the rule's ranges and the used range alone: at most the
        // two ends of each row, which is what deriving FS-01 §3's extent costs and no more.
        var counted = Counted.Of(Tall());
        var domain = new CfDomain(counted.Sheet);

        long metered = domain.CellsFor([CfSheet.Range("A1", "T200")]);

        metered.ShouldBe(Rows * Columns);
        counted.CellReads.ShouldBeLessThanOrEqualTo(2 * Rows);

        // The same number the walk would have reported, so the caps child is metering the quantity
        // it will later be handed — and the walk is what the reading above was cheaper than.
        counted.Forget();
        domain.StatisticsFor([CfSheet.Range("A1", "T200")]).DomainCells.ShouldBe(metered);
        counted.CellReads.ShouldBeGreaterThanOrEqualTo(Rows * Columns);
    }

    [Fact]
    public void The_sheets_used_range_is_derived_once_however_many_rules_ask_for_theirs()
    {
        // §4 intersects every rule's ranges with "the sheet's used range" — one rectangle, the same
        // for all of them. Deriving it per rule is the shape that turns §8's 65 536 rules into
        // 65 536 passes over the sheet, and it is invisible in every answer.
        var counted = Counted.Of(Tall());
        var domain = new CfDomain(counted.Sheet);

        domain.CellsFor([CfSheet.Range("A1", "A1")]);
        counted.RowReads.ShouldBe(Rows);
        counted.Forget();

        for (int row = 2; row <= 20; row++)
        {
            domain.CellsFor([new CellRange(new CellRef(row, 1), new CellRef(row, Columns))]);
        }

        counted.RowReads.ShouldBe(0);
        counted.CellReads.ShouldBe(0);
    }

    [Fact]
    public void Two_rules_forcing_their_slots_do_not_walk_the_sheet_twice()
    {
        // The finding at the level it is about: §7's slot is per rule, and what the slots share is
        // the sheet. Two rules of one cell each cost the extent once and their own cells twice —
        // not two passes over everything, which is what a `Compute(sheet, ranges)` that derived its
        // own used range and scanned for its own values would cost.
        var counted = Counted.Of(Tall());
        CfRule first = Rule(1, CfSheet.Range("C100", "C100"));
        CfRule second = Rule(2, CfSheet.Range("E101", "E101"));
        CfEvaluator evaluator = Over(counted, first, second);

        evaluator.StatisticsFor(first).Count.ShouldBe(1);
        evaluator.StatisticsFor(second).Count.ShouldBe(1);

        counted.RowReads.ShouldBeLessThan(2 * Rows);
        counted.CellReads.ShouldBeLessThan(Rows * Columns);

        // Non-vacuity: the same two rules over the whole sheet do read all of it, so the counter is
        // measuring the walk and not something the evaluator stopped doing.
        var covering = Counted.Of(Tall());
        CfRule sheetWide = Rule(1, CfSheet.Range("A1", "T200"));
        Over(covering, sheetWide).StatisticsFor(sheetWide).Count.ShouldBe(Rows * Columns);

        covering.CellReads.ShouldBeGreaterThanOrEqualTo(Rows * Columns);
    }

    [Fact]
    public void The_evaluator_publishes_the_domain_a_caps_child_meters_a_rule_from()
    {
        // §8's caps child needs the size of a rule's domain before deciding whether the rule is
        // walked, and the evaluator is where the sheet's rules and its used range already are. The
        // number it reads there is the number the statistics report, so a cap measured against one
        // and a domain reported by the other cannot disagree.
        var counted = Counted.Of(Tall());
        CfRule rule = Rule(1, CfSheet.Range("B2", "D40"));
        CfEvaluator evaluator = Over(counted, rule);

        long metered = evaluator.Domain.CellsFor(rule.Ranges);

        metered.ShouldBe(3 * 39);
        counted.CellReads.ShouldBeLessThanOrEqualTo(2 * Rows);
        evaluator.StatisticsFor(rule).DomainCells.ShouldBe(metered);
    }

    /// <summary>Rows 1–200 by columns A–T, every cell holding a number of its own.</summary>
    private static Sheet Tall() => CfSheet.OfNumbers(
    [
        .. Enumerable.Range(1, Rows).SelectMany(static row =>
            Enumerable.Range(1, Columns).Select(column =>
                (new CellRef(row, column).ToA1(), (double)((row * 100) + column)))),
    ]);

    private static CfEvaluator Over(Counted counted, params CfRule[] rules) => CfEvaluator.Create(
        counted.Sheet with
        {
            ConditionalFormatting = [new CfBlock([CfSheet.Range("A1", "T200")], rules, Pivot: false)],
        },
        Styles,
        new ReportBuilder(CfWarnings.Messages),
        CfRun.Context,
        CfRun.Limits);

    private static CfRule Rule(int priority, CellRange range) => new(
        Priority: priority,
        Type: CfRuleType.CellIs,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [range],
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

    /// <summary>A sheet that counts every read made of its rows and of their cells.</summary>
    private sealed class Counted
    {
        private readonly CountingList<Row> _rows;
        private readonly IReadOnlyList<CountingList<Cell>> _cells;

        private Counted(Sheet sheet, CountingList<Row> rows, IReadOnlyList<CountingList<Cell>> cells)
        {
            Sheet = sheet;
            _rows = rows;
            _cells = cells;
        }

        internal Sheet Sheet { get; }

        internal int RowReads => _rows.Reads;

        internal long CellReads => _cells.Sum(static list => (long)list.Reads);

        internal static Counted Of(Sheet sheet)
        {
            List<CountingList<Cell>> cells = [];
            List<Row> rows = [];

            foreach (Row row in sheet.Rows)
            {
                var counted = new CountingList<Cell>(row.Cells);
                cells.Add(counted);
                rows.Add(row with { Cells = counted });
            }

            var countedRows = new CountingList<Row>(rows);
            return new Counted(sheet with { Rows = countedRows }, countedRows, cells);
        }

        internal void Forget()
        {
            _rows.Forget();
            foreach (CountingList<Cell> list in _cells)
            {
                list.Forget();
            }
        }
    }

    /// <summary>A list that answers exactly as the one it wraps, and remembers being asked.</summary>
    private sealed class CountingList<T>(IReadOnlyList<T> inner) : IReadOnlyList<T>
    {
        internal int Reads { get; private set; }

        public int Count => inner.Count;

        public T this[int index]
        {
            get
            {
                Reads++;
                return inner[index];
            }
        }

        public IEnumerator<T> GetEnumerator()
        {
            // Counted too: an enumeration reads every entry, and a walk that reached for one would
            // be exactly the unbounded shape these tests exist to catch.
            for (int at = 0; at < inner.Count; at++)
            {
                yield return this[at];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        internal void Forget() => Reads = 0;
    }
}
