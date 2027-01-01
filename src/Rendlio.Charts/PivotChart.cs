using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// What a pivot chart says of the pivot table it stands for and of its field buttons: <c>c:pivotSource</c> and
/// <c>c14:pivotOptions</c> (FS-05 §4.10).
/// </summary>
/// <param name="Table"><c>c:pivotSource/c:name</c>: the pivot table, as <c>[file]Sheet!Name</c>.</param>
/// <param name="Filters"><c>c14:dropZoneFilter</c>: the page fields have buttons.</param>
/// <param name="Categories"><c>c14:dropZoneCategories</c>: the row fields have.</param>
/// <param name="Values"><c>c14:dropZoneData</c>: the value fields have.</param>
/// <param name="Series"><c>c14:dropZoneSeries</c>: the column fields have.</param>
/// <param name="Visible"><c>c14:dropZonesVisible</c>: whether any button is there at all.</param>
public sealed record PivotChart(string Table, bool Filters, bool Categories, bool Values, bool Series, bool Visible)
{
    /// <summary>
    /// The fields of that pivot table, or <see langword="null"/> where no button is shown or the workbook has no such
    /// table. The chart part does not state them (<see cref="WithFields"/>).
    /// </summary>
    public PivotFieldNames? Fields { get; init; }

    /// <summary>Gives each chart that shows field buttons the fields of its pivot table.</summary>
    /// <param name="charts">The charts, by part name.</param>
    /// <param name="workbook">The workbook whose sheets hold the pivot tables.</param>
    /// <param name="package">The container.</param>
    /// <param name="graph">The part graph.</param>
    /// <param name="governor">The run's governor.</param>
    /// <param name="report">The run accumulator: a part that cannot be read is reported there.</param>
    /// <returns>The charts, the same ones where none shows a button.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitException">A limit was breached while reading (exit 4).</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9).</exception>
    public static IReadOnlyDictionary<string, ChartSpace> WithFields(
        IReadOnlyDictionary<string, ChartSpace> charts,
        WorkbookModel workbook,
        GuardedPackage package,
        OpcPartGraph graph,
        ResourceGovernor governor,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(charts);
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(report);

        if (!charts.Values.Any(static chart => chart.Pivot is { Visible: true }))
        {
            return charts;
        }

        // A file's name may hold a "!" and a bracket and so may a pivot table's, so the end of the name is compared and
        // not taken apart.
        (string End, string Part)[] tables =
        [
            .. from sheet in workbook.Sheets
               from pivot in sheet.PivotTables
               where pivot is { Name: not null, PartName: not null }
               select ("]" + sheet.Name + "!" + pivot.Name, pivot.PartName),
        ];
        var fields = new PivotFieldReader(package, graph, governor, report);
        var joined = new Dictionary<string, ChartSpace>(OpcPartName.Comparer);
        foreach ((string part, ChartSpace chart) in charts)
        {
            joined[part] = chart.Pivot is { Visible: true } pivot
                && Array.Find(tables, one => pivot.Table.EndsWith(one.End, StringComparison.Ordinal)).Part is { } table
                    ? chart with { Pivot = pivot with { Fields = fields.Read(table) } }
                    : chart;
        }

        return joined;
    }
}
