using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-12 §5's grid budget (<c>RENDLIO_MAX_GRID_ENTRIES</c>, W8114) on its own: the row it reads, the
/// arithmetic, the breach, and the fault the breach carries.
/// </summary>
public sealed class GridBudgetTests
{
    /// <summary>A whole column of the addressable sheet — FS-01 §4.6's reading of <c>$A:$A</c>.</summary>
    private static readonly CellRange FullColumn = new(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 1));

    [Fact]
    public void The_row_is_FS_12s_and_the_budget_reads_it()
    {
        // Quoted from FS-12 §5's table the way ResourceLimitsTests quotes every other default: the
        // number is the contract an operator reads, and the row is the one this module spends.
        ResourceLimits.Defaults.MaxGridEntries.ShouldBe(10_000_000L);

        LimitDefinition row = ResourceLimitRegistry.For(LimitKind.GridEntries);
        row.EnvironmentVariable.ShouldBe("RENDLIO_MAX_GRID_ENTRIES");
        row.WarningCode.ShouldBe(SecurityWarnings.GridEntriesExceeded);
        SecurityWarnings.GridEntriesExceeded.ShouldBe("W8114");

        GridBudget.For(ResourceLimits.Defaults).Limit.ShouldBe(ResourceLimits.Defaults.MaxGridEntries);
        GridBudget.For(ResourceLimits.Defaults with { MaxGridEntries = 7 }).Limit.ShouldBe(7L);
        GridBudget.For(ResourceLimits.Defaults).Committed.ShouldBe(0L);
    }

    [Fact]
    public void The_override_reaches_the_budget_through_the_registrys_own_resolution()
    {
        // FS-12 §5's precedence has one implementation, and this row goes through it like every
        // other: set the variable and the value the budget reads moves. Through FromEnvironment's
        // injected lookup rather than the process environment — FS-00 §3 R4 keeps the ambient read
        // at the composition root, which is also what makes this a pure function to test.
        var limits = ResourceLimits.FromEnvironment(
            name => string.Equals(name, "RENDLIO_MAX_GRID_ENTRIES", StringComparison.Ordinal) ? "12" : null);

        limits.MaxGridEntries.ShouldBe(12L);
        GridBudget.For(limits).Limit.ShouldBe(12L);

        // And an unparseable value is FS-12 §5's usage error, not a clamp and not a default.
        Should.Throw<LimitOverrideException>(() => ResourceLimits.FromEnvironment(
                name => string.Equals(name, "RENDLIO_MAX_GRID_ENTRIES", StringComparison.Ordinal) ? "0" : null))
            .Message.ShouldContain("RENDLIO_MAX_GRID_ENTRIES");
    }

    [Fact]
    public void Commits_inside_the_cap_accumulate_and_exactly_the_cap_is_accepted()
    {
        var budget = new GridBudget(10);

        budget.Commit(4);
        budget.Commit(0);
        budget.Commit(6);

        budget.Committed.ShouldBe(10L);
    }

    [Fact]
    public void One_entry_past_the_cap_is_W8114_at_exit_4_quoting_the_total_reached()
    {
        var budget = new GridBudget(10);
        budget.Commit(6);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(() => budget.Commit(5));

        refusal.Kind.ShouldBe(LimitKind.GridEntries);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.GridEntriesExceeded);
        refusal.Fault.Severity.ShouldBe(WarningSeverity.Error);
        refusal.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        refusal.Fault.ExitCode.ShouldBe(4);

        // The running total including the sheet that breached — what the layout stage would have
        // materialised, not the cap plus one: the sheet is refused whole, so the number an operator
        // sees is the one that would have been allocated. The template is FS-12 §Warning codes' row,
        // verbatim.
        refusal.Message.ShouldBe(
            "W8114: Print-area grids total 11 rows and columns; limit is 10 (RENDLIO_MAX_GRID_ENTRIES)");
    }

    [Fact]
    public void Entries_are_one_per_row_plus_one_per_column_of_the_grid_range()
    {
        // The grid is two lists, not a matrix (FS-03 §13's SheetGrid): a 4 × 3 range is seven
        // records rather than twelve, and a single cell is two.
        GridBudget.Entries(new CellRange(new CellRef(1, 1), new CellRef(1, 1))).ShouldBe(2L);
        GridBudget.Entries(new CellRange(new CellRef(1, 1), new CellRef(4, 3))).ShouldBe(7L);
        GridBudget.Entries(new CellRange(new CellRef(10, 2), new CellRef(40, 2))).ShouldBe(32L);

        // FS-01 §4.6's two whole-axis readings, and the whole addressable sheet — the extent T17's
        // area costs before the page cap refuses it, well inside this row's default.
        GridBudget.Entries(FullColumn).ShouldBe(1_048_577L);
        GridBudget.Entries(new CellRange(new CellRef(1, 1), new CellRef(1, CellRef.MaxColumn))).ShouldBe(16_385L);
        GridBudget.Entries(new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, CellRef.MaxColumn)))
            .ShouldBe(1_064_960L);
        1_064_960L.ShouldBeLessThan(ResourceLimits.Defaults.MaxGridEntries);
    }

    [Fact]
    public void A_union_of_full_height_areas_cannot_overflow_the_arithmetic()
    {
        // FS-12 §2 T18: about 2 500 `Sheet1!$A:$A` members fit the 32 767-character string cap, and
        // their entries sum to 2.6 × 10⁹ — past int.MaxValue. An int sum would wrap negative there,
        // and ThrowIfNegative would then refuse it as a caller error rather than as the limit it is,
        // which is why Entries returns the type the sum is taken in.
        long entries = 0;
        for (int member = 0; member < 2_500; member++)
        {
            entries += GridBudget.Entries(FullColumn);
        }

        entries.ShouldBe(2_621_442_500L);
        entries.ShouldBeGreaterThan(int.MaxValue);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => GridBudget.For(ResourceLimits.Defaults).Commit(entries));

        refusal.Message.ShouldBe(
            "W8114: Print-area grids total 2621442500 rows and columns; limit is 10000000 (RENDLIO_MAX_GRID_ENTRIES)");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_message_reads_the_same_under_a_foreign_culture(string culture)
    {
        // FS-09 §6: a warning that reads differently on a German or Arabic host is not a
        // machine-readable report. The total W8114 carries is the largest number any FS-12 row
        // prints — larger than W8113's — so a group separator would show up here first.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
                () => new GridBudget(10_000_000).Commit(2_621_442_500L));

            refusal.Message.ShouldBe(
                "W8114: Print-area grids total 2621442500 rows and columns; limit is 10000000 (RENDLIO_MAX_GRID_ENTRIES)");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_zero_cap_admits_a_workbook_that_prints_nothing_and_refuses_the_first_entry()
    {
        // Zero is not a legal override (FS-12 §5: strictly greater than zero) but the type admits
        // it, so its meaning is pinned rather than left to arithmetic: no grid is built, and a
        // workbook whose sheets all print nothing is still inside it.
        var budget = new GridBudget(0);

        budget.Commit(0);
        Should.Throw<ResourceLimitException>(() => budget.Commit(1));
    }

    [Fact]
    public void The_published_default_refuses_the_legitimate_workbook_FS_12_OPEN_17_names()
    {
        // FS-12 OPEN-17 is explicit that 10,000,000 is a first cut a legitimate file can reach:
        // "ten sheets of a million half-point rows each are ten million cells, under 8,000 pages and
        // 10,485,770 entries", and such a file "meets W8114 and has to raise the variable". That is
        // the shipped behaviour rather than a defect — the row is tunable exactly so this workbook
        // has a way out — but it is the arithmetic a later change to the default has to come back to,
        // and nothing else in the tree holds the number. Charged against the real budget at the real
        // default rather than paginated: nine full-height sheets fit, and the tenth is the breach.
        var budget = GridBudget.For(ResourceLimits.Defaults);
        for (int sheet = 1; sheet <= 9; sheet++)
        {
            budget.Commit(GridBudget.Entries(FullColumn));
        }

        budget.Committed.ShouldBe(9L * (CellRef.MaxRow + 1L));
        budget.Committed.ShouldBeLessThanOrEqualTo(ResourceLimits.Defaults.MaxGridEntries);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => budget.Commit(GridBudget.Entries(FullColumn)));

        long entries = 10L * (CellRef.MaxRow + 1L);
        entries.ShouldBe(10_485_770L);
        refusal.Message.ShouldBe(string.Create(
            CultureInfo.InvariantCulture,
            $"W8114: Print-area grids total {entries} rows and columns; limit is 10000000 (RENDLIO_MAX_GRID_ENTRIES)"));

        // And it is under the §5 rows that could otherwise have refused it first, which is what makes
        // this a false positive of this row rather than a workbook some other cap catches anyway: ten
        // whole columns are 10,485,760 used-range cells, a fifth of RENDLIO_MAX_CELLS.
        (10L * CellRef.MaxRow).ShouldBe(10_485_760L);
        (10L * CellRef.MaxRow).ShouldBeLessThan(ResourceLimits.Defaults.MaxUsedRangeCells);

        // The code and the open decision cannot drift apart: OPEN-17 carries the same number, and
        // stays open — a resolved row would have moved the default this test reads.
        string fs12 = RepoPaths.Text("docs/FS/FS-12-security-hostile-files.md");
        fs12.ShouldContain("under 8,000 pages and 10,485,770 entries");
        fs12.ShouldContain("| OPEN-17 | open |");
    }

    [Fact]
    public void Negative_arguments_a_transposed_range_and_a_null_registry_are_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new GridBudget(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => new GridBudget(10).Commit(-1));

        // A rectangle whose corners are the wrong way round is a caller's defect, refused loudly
        // rather than charged as a negative extent — the reading SheetGridBuilder gives the same shape.
        Should.Throw<ArgumentOutOfRangeException>(
            () => GridBudget.Entries(new CellRange(new CellRef(4, 1), new CellRef(1, 1))));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GridBudget.Entries(new CellRange(new CellRef(1, 3), new CellRef(1, 1))));

        Should.Throw<ArgumentNullException>(() => GridBudget.For(null!));
    }
}
