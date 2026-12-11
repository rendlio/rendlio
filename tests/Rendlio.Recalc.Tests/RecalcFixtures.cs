using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Recalc.Tests;

/// <summary>
/// The pieces FS-11 §2.7's managed half needs to run: a two-sheet model, a governor, and a budget
/// hook that meters like FS-04 §8's third cap does.
/// </summary>
internal static class RecalcFixtures
{
    /// <summary>FS-04 §5.7's R for these tests — a stated date, which is §5.7's first branch.</summary>
    internal static DateOnly ReferenceDate { get; } = new(2024, 1, 17);

    /// <summary>A model with two empty sheets, enough to index and to carry a date system.</summary>
    /// <param name="dateSystem">The workbook's date system (FS-01 §4.4).</param>
    /// <returns>The model.</returns>
    internal static WorkbookModel Workbook(DateSystem dateSystem = DateSystem.Date1900) => new(
        dateSystem,
        [Sheet(0, "Sheet1"), Sheet(1, "Sheet2")],
        DefinedNames: [],
        DocProps: null,
        new WorkbookDetections(false, false, false, false, false, false, false, false));

    /// <summary>A governor over the default FS-12 §5 limits, with one cap overridden.</summary>
    /// <param name="maxCfEvaluations">FS-04 §8's third cap, which FS-11 §2.7 (f) spends.</param>
    /// <returns>The governor. The caller disposes it.</returns>
    internal static ResourceGovernor Governor(long maxCfEvaluations = 10_000_000L) =>
        new(ResourceLimits.Defaults with { MaxCfEvaluations = maxCfEvaluations }, CancellationToken.None);

    /// <summary>
    /// FS-11 §2.7 (f)'s budget hook, metering like FS-04 §8's third cap: <paramref name="budget"/>
    /// units and no more, recording every ask.
    /// </summary>
    /// <param name="budget">How many (rule, cell) pairs the sheet may spend.</param>
    /// <param name="asks">Every count the hook was called with, in order.</param>
    /// <returns>The hook.</returns>
    internal static Func<int, bool> Budget(long budget, List<int> asks)
    {
        long spent = 0;
        return count =>
        {
            asks.Add(count);
            if (spent + count > budget)
            {
                return false;
            }

            spent += count;
            return true;
        };
    }

    /// <summary>A budget nothing can exhaust, for the tests that are not about the cap.</summary>
    /// <returns>A hook that always grants.</returns>
    internal static Func<int, bool> Unlimited() => static _ => true;

    /// <summary>
    /// An <see cref="EngineSource"/> over an engine this test already has — the shape every caller
    /// that composed its own engine takes, which reports no probe detail because it ran no probe.
    /// </summary>
    /// <param name="engine">The engine, or <see langword="null"/> for FS-11 §2.7 (g) case 1.</param>
    /// <returns>The source. <see cref="FormattingEvaluation"/> calls it on the first rule that asks.</returns>
    internal static EngineSource Source(IRecalcEngine? engine) =>
        (out string? unavailableDetail) =>
        {
            unavailableDetail = null;
            return engine;
        };

    /// <summary>A run of cells down one column, which is the shape a <c>@sqref</c> column takes.</summary>
    /// <param name="count">How many.</param>
    /// <param name="column">Which column, 1-based.</param>
    /// <returns>The cells, top to bottom.</returns>
    internal static CellRef[] Column(int count, int column = 4)
    {
        var cells = new CellRef[count];
        for (int at = 0; at < count; at++)
        {
            cells[at] = new CellRef(at + 1, column);
        }

        return cells;
    }

    private static Sheet Sheet(int index, string name) => new(
        index,
        index + 1,
        name,
        SheetKind.Worksheet,
        SheetVisibility.Visible,
        RightToLeft: false,
        SheetFormat.Unspecified,
        Columns: [],
        Rows: [],
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        Print: null,
        SheetDetections.None,
        Drawings: []);
}
