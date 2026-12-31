using System.Globalization;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-12 §5's page budget (<c>RENDLIO_MAX_PAGES</c>, W8113) on its own: the row it reads, the
/// arithmetic, the breach, and the fault the breach carries.
/// </summary>
public sealed class PageBudgetTests
{
    [Fact]
    public void The_row_is_FS_12s_and_the_budget_reads_it()
    {
        // Quoted from FS-12 §5's table the way ResourceLimitsTests quotes every other default: the
        // number is the contract an operator reads, and the row is the one this module spends.
        ResourceLimits.Defaults.MaxPages.ShouldBe(10_000);

        LimitDefinition row = ResourceLimitRegistry.For(LimitKind.Pages);
        row.EnvironmentVariable.ShouldBe("RENDLIO_MAX_PAGES");
        row.WarningCode.ShouldBe(SecurityWarnings.PagesExceeded);
        SecurityWarnings.PagesExceeded.ShouldBe("W8113");

        PageBudget.For(ResourceLimits.Defaults).Limit.ShouldBe(ResourceLimits.Defaults.MaxPages);
        PageBudget.For(ResourceLimits.Defaults with { MaxPages = 7 }).Limit.ShouldBe(7L);
        PageBudget.For(ResourceLimits.Defaults).Committed.ShouldBe(0L);
    }

    [Fact]
    public void The_override_reaches_the_budget_through_the_registrys_own_resolution()
    {
        // FS-12 §5's precedence has one implementation, and this row goes through it like every
        // other: set the variable and the value the budget reads moves. Through FromEnvironment's
        // injected lookup rather than the process environment — FS-00 §3 R4 keeps the ambient read
        // at the composition root, which is also what makes this a pure function to test.
        var limits = ResourceLimits.FromEnvironment(
            name => string.Equals(name, "RENDLIO_MAX_PAGES", StringComparison.Ordinal) ? "12" : null);

        limits.MaxPages.ShouldBe(12);
        PageBudget.For(limits).Limit.ShouldBe(12L);

        // And an unparseable value is FS-12 §5's usage error, not a clamp and not a default.
        Should.Throw<LimitOverrideException>(() => ResourceLimits.FromEnvironment(
                name => string.Equals(name, "RENDLIO_MAX_PAGES", StringComparison.Ordinal) ? "0" : null))
            .Message.ShouldContain("RENDLIO_MAX_PAGES");
    }

    [Fact]
    public void Commits_inside_the_cap_accumulate_and_exactly_the_cap_is_accepted()
    {
        var budget = new PageBudget(10);

        budget.Commit(4);
        budget.Commit(0);
        budget.Commit(6);

        budget.Committed.ShouldBe(10L);
    }

    [Fact]
    public void One_page_past_the_cap_is_W8113_at_exit_4_quoting_the_total_reached()
    {
        var budget = new PageBudget(10);
        budget.Commit(6);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(() => budget.Commit(5));

        refusal.Kind.ShouldBe(LimitKind.Pages);
        refusal.Fault.Code.ShouldBe(SecurityWarnings.PagesExceeded);
        refusal.Fault.Severity.ShouldBe(WarningSeverity.Error);
        refusal.Fault.Terminal.ShouldBe(TerminalCondition.ResourceLimit);
        refusal.Fault.ExitCode.ShouldBe(4);

        // The running total including the area that breached — the count pagination reached, not
        // the cap plus one: the area is refused whole, so the number an operator sees is the one
        // that would have been allocated. The template is FS-12 §Warning codes' row, verbatim.
        refusal.Message.ShouldBe("W8113: Pagination reached 11 pages; limit is 10 (RENDLIO_MAX_PAGES)");
    }

    [Fact]
    public void The_full_addressable_sheet_cannot_overflow_the_arithmetic()
    {
        // §6.3 step 4 gives an oversize column a strip of its own and an oversize row a band of its
        // own, so a hostile sheet can reach one page per cell: 16 384 × 1 048 576 = 2^34, four bits
        // past an int. An int product wraps to exactly zero there — the one number a cap waves
        // through — which is why the product is taken in long before anything compares it.
        long pages = PageBudget.Pages(16_384, 1_048_576);

        pages.ShouldBe(17_179_869_184L);
        pages.ShouldBe(1L << 34);

        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
            () => PageBudget.For(ResourceLimits.Defaults).Commit(pages));

        refusal.Message.ShouldBe(
            "W8113: Pagination reached 17179869184 pages; limit is 10000 (RENDLIO_MAX_PAGES)");
    }

    [Fact]
    public void Cells_on_the_pages_add_up_to_the_cell_cap_and_one_more_is_W8108()
    {
        var budget = PageBudget.For(ResourceLimits.Defaults with { MaxUsedRangeCells = 10 });
        var place = ReportLocation.ForCell("Data", "A1:B5");

        budget.CommitCells(4, place);
        budget.CommitCells(6, place);
        ResourceLimitException refusal = Should.Throw<ResourceLimitException>(() => budget.CommitCells(1, place));

        refusal.Kind.ShouldBe(LimitKind.UsedRangeCells);
        refusal.Fault.ExitCode.ShouldBe(4);
        refusal.Fault.Location.ShouldBe(place);
        refusal.Message.ShouldBe("W8108: Cells on the pages total 11; limit is 10 (RENDLIO_MAX_CELLS)");

        // The pages are counted beside them and not with them.
        budget.Committed.ShouldBe(0);
        new PageBudget(1).CommitCells(long.MaxValue);
    }

    [Fact]
    public void A_number_of_cells_past_a_long_is_refused_and_does_not_wrap()
    {
        // 2^34 pages, each with title bands of 2^34 cells: the product wraps to nothing in 64 bits.
        long many = PageBudget.Cells((1L << 34, 1L << 34), (1L << 34, 1L << 34));
        many.ShouldBe(long.MaxValue);
        PageBudget.Cells((3, 3), (5, 5)).ShouldBe(15);

        // Of ten columns and seven rows, three and five shown: five whole rows, and the three columns in the others.
        PageBudget.Cells((3, 10), (5, 7)).ShouldBe((5 * 10) + (3 * 2));
        PageBudget.Cells((0, 10), (0, 7)).ShouldBe(0);

        // And so does a sum, under a cap set as high as it goes.
        var budget = new PageBudget(1, long.MaxValue);
        budget.CommitCells(many);
        Should.Throw<ResourceLimitException>(() => budget.CommitCells(1)).Kind.ShouldBe(LimitKind.UsedRangeCells);
    }

    [Fact]
    public void The_refusal_carries_the_area_that_asked_for_the_pages()
    {
        var place = ReportLocation.ForCell("Data", "A1:A1048576");

        Should.Throw<ResourceLimitException>(() => new PageBudget(1).Commit(2, place)).Fault.Location.ShouldBe(place);
        Should.Throw<ResourceLimitException>(() => new PageBudget(1).Commit(2)).Fault.Location.ShouldBeNull();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_message_reads_the_same_under_a_foreign_culture(string culture)
    {
        // FS-09 §6: a warning that reads differently on a German or Arabic host is not a
        // machine-readable report. The counts W8113 carries are the largest numbers any FS-12 row
        // prints, so a group separator would show up here first.
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            ResourceLimitException refusal = Should.Throw<ResourceLimitException>(
                () => new PageBudget(10_000).Commit(38_191_978));

            refusal.Message.ShouldBe(
                "W8113: Pagination reached 38191978 pages; limit is 10000 (RENDLIO_MAX_PAGES)");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_zero_cap_admits_an_empty_workbook_and_refuses_the_first_page()
    {
        // Zero is not a legal override (FS-12 §5: strictly greater than zero) but the type admits
        // it, so its meaning is pinned rather than left to arithmetic: nothing paginates, and a
        // workbook with no pages at all is still inside it.
        var budget = new PageBudget(0);

        budget.Commit(0);
        Should.Throw<ResourceLimitException>(() => budget.Commit(1));
    }

    [Fact]
    public void Negative_arguments_and_a_null_registry_are_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new PageBudget(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => new PageBudget(10).Commit(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => PageBudget.Pages(-1, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => PageBudget.Pages(1, -1));
        Should.Throw<ArgumentOutOfRangeException>(() => new PageBudget(10, -1));
        Should.Throw<ArgumentOutOfRangeException>(() => new PageBudget(10).CommitCells(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => PageBudget.Cells((-1, 1), (1, 1)));
        Should.Throw<ArgumentOutOfRangeException>(() => PageBudget.Cells((2, 1), (1, 1)));
        Should.Throw<ArgumentOutOfRangeException>(() => PageBudget.Cells((1, 1), (-1, 1)));
        Should.Throw<ArgumentOutOfRangeException>(() => PageBudget.Cells((1, 1), (2, 1)));
        Should.Throw<ArgumentNullException>(() => PageBudget.For(null!));
    }
}
