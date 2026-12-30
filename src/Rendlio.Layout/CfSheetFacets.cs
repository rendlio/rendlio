using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What one sheet's conditional formatting decided about each of its cells, asked for by every layer
/// that draws a cell and worked out once.
/// </summary>
/// <remarks>
/// <para><b>Once per cell and not once per layer.</b> A cell is asked about by §7's gridlines, by the
/// fill, the bar, the border pass — which asks for the neighbours' borders too — and the cell content,
/// on every page that shows it. FS-04 §8 caps the evaluations of a sheet, and that cap is on the rules
/// and the cells the file states: asking again must not spend it.</para>
/// <para><b>An engine fault takes earlier answers back.</b> FS-11 §2.7 (g) case 2 makes a fault a fact
/// about the rule, so a rule the engine fails on at one cell paints none. The answers kept so far are
/// dropped at the next question after a fault, and worked out again without the rule.</para>
/// <para>Not safe for several threads. One layout runs on one.</para>
/// </remarks>
internal sealed class CfSheetFacets : ICellFacets
{
    private readonly Dictionary<CellRef, CfResolvedFacets> _answers = [];
    private int _faults;

    /// <summary>Binds the answers to one sheet's evaluation. Nothing is evaluated until something asks.</summary>
    /// <param name="evaluator">The sheet's evaluator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="evaluator"/> is <see langword="null"/>.</exception>
    internal CfSheetFacets(CfEvaluator evaluator)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        Evaluator = evaluator;
    }

    /// <summary>The evaluation behind the answers.</summary>
    internal CfEvaluator Evaluator { get; }

    /// <summary>What the sheet's rules decided for one cell.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The facets; <see cref="CfResolvedFacets.None"/> when no rule covers the cell.</returns>
    internal CfResolvedFacets At(CellRef cell)
    {
        if (_faults != Evaluator.Faults)
        {
            _faults = Evaluator.Faults;
            _answers.Clear();
        }

        if (_answers.TryGetValue(cell, out CfResolvedFacets? known))
        {
            return known;
        }

        CfResolvedFacets facets = Evaluator.Evaluate(cell, out bool covered);

        // Only a covered cell is remembered: a cell outside every rule costs one look into the index,
        // and there are as many of those as the page has cells.
        if (covered)
        {
            _answers[cell] = facets;
        }

        return facets;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><paramref name="sheet"/> is not the evaluated sheet.</exception>
    public CfResolvedFacets For(Sheet sheet, CellRef cell)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (!ReferenceEquals(sheet, Evaluator.Sheet))
        {
            throw new ArgumentException(
                "The sheet is not the one these answers are for; FS-04's rules are per sheet.",
                nameof(sheet));
        }

        return At(cell);
    }

    /// <summary>
    /// FS-11 §2.7 (b)'s pass over the cells the sheet prints, ahead of the first layer that asks about
    /// one: the formulas are then evaluated in batches, a rule at a time, instead of cell by cell.
    /// </summary>
    /// <param name="areas">The sheet's paginated print areas.</param>
    /// <exception cref="ArgumentNullException"><paramref name="areas"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// A sheet with no such rule pays nothing. The cells are the areas' own, rows ascending and columns
    /// ascending within one, hidden entries left out: §7 excludes them from rendering.
    /// </remarks>
    internal void Prepare(IReadOnlyList<AreaPages> areas)
    {
        ArgumentNullException.ThrowIfNull(areas);

        if (!Evaluator.HasPreparedExpressions)
        {
            return;
        }

        // Walked and not listed: a print area can name more cells than a list of them would fit in memory.
        Evaluator.RunFormattingPass(
            from area in areas
            from row in area.Grid.Rows
            where row.HeightPt > 0.0
            from column in area.Grid.Cols
            where column.WidthPt > 0.0
            select new CellRef(row.Index, column.Index));
    }
}
