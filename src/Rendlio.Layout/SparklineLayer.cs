using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One sparkline that will be drawn: its host cell, the options it inherits from its group, the
/// points FS-04 §9.3 read for it, and the axis §9.4 gives them.
/// </summary>
/// <remarks>
/// Only a <em>drawable</em> sparkline reaches this record. <see cref="SparklineLayer"/> has already
/// reported the ones §9.6 refuses, so a paint site holding one of these never has to re-decide
/// whether to draw it — it asks <see cref="SparklinePlot.Build"/> for the ops and places them.
/// </remarks>
/// <param name="Host">The cell the sparkline is drawn in (§9.1's <c>xm:sqref</c>).</param>
/// <param name="Group">The group whose attributes and colours it shares.</param>
/// <param name="Series">Its points, each in its slot (§9.3, §9.4).</param>
/// <param name="Scale">Its value axis, or null for one that draws nothing.</param>
internal sealed record SparklineCell(
    CellRef Host,
    SparklineGroup Group,
    SparklineSeries Series,
    SparklineScale? Scale);

/// <summary>
/// FS-04 §9.6: what a sheet's sparkline groups contribute to the report, and which of them are
/// drawn.
/// </summary>
/// <remarks>
/// <para><b>One occurrence per sparkline</b> — not per group, and not per cell of its source range.
/// §9.6 says so, and it is the unit a reader can act on: a group of twelve sparklines that the
/// engine refused is twelve marks missing from twelve cells.</para>
/// <para><b>No warning code is raised.</b> §9.6 states outright that the section owns none: every
/// W25xx code is a statement about a conditional-formatting <em>rule</em>, and a sparkline is not
/// one. The three feature rows carry the whole of what the report owes a reader here.</para>
/// <para><b>Why the plan and the paint are separate.</b> The report entry is owed "at the moment of
/// the decision" (FS-00 §3 R2), and the decision — draw, or refuse — is made from the group and the
/// values alone, with no rectangle in sight. Pagination decides which cells are on a page long after
/// that, and a sparkline in a file is a sparkline in the report whether or not a page happened to
/// hold its cell.</para>
/// </remarks>
public static class SparklineLayer
{
    /// <summary>
    /// The detail §9.6 gives every sparkline <see cref="Plan"/> hands to the page. One string for the
    /// whole aggregate, because FS-09 keeps the first non-null detail per (feature, status) and a
    /// per-site wording would make which one the report shows depend on read order.
    /// </summary>
    internal const string ApproximatedDetail =
        "Sparkline drawn as lines and shapes, where Excel prints a picture at 200 dots per inch: the marks are "
        + "Excel's to within one of those dots, and their edges are sharper.";

    /// <summary>The detail of a sparkline that Excel does not print either (FS-03 §5.5).</summary>
    internal const string NotPrintedDetail =
        "Sparkline not drawn: its sheet prints in black and white or in draft quality, and Excel "
        + "prints no sparkline of such a sheet, so nothing is missing.";

    /// <summary>The detail §9.6 gives a sparkline whose values are too far apart to be subtracted.</summary>
    internal const string SpanOverflowDetail =
        "Sparkline not drawn: the two ends of its axis are further apart than a number can hold, so no mark can "
        + "be placed.";

    /// <summary>The detail §9.6 gives a sparkline whose <c>xm:f</c> does not resolve.</summary>
    internal const string UnresolvedRangeDetail =
        "Sparkline not drawn: its xm:f is not a single rectangle of cells, or names a sheet this workbook does "
        + "not hold. The formula is read as a reference and never calculated.";

    /// <summary>The detail §9.6 gives a sparkline whose range is more than one row and one column.</summary>
    internal const string BlockRangeDetail =
        "Sparkline not drawn: its data range is several rows and several columns. Excel does not open a workbook "
        + "that states one.";

    /// <summary>How many cells the sparklines of one sheet may name together: as many as one column has.</summary>
    /// <remarks>
    /// The longest range Excel takes is a column, and a file states it in twelve characters. Every point is
    /// a mark on the page, of up to a kilobyte while the page is made.
    /// </remarks>
    internal const int MaxCells = 1_048_576;

    /// <summary>The detail §9.6 gives a sparkline past <see cref="MaxCells"/>.</summary>
    internal const string TooManyCellsDetail =
        "Sparkline not drawn: with its data range the sparklines of the sheet name more than 1,048,576 cells, "
        + "which is as many as one column has.";

    /// <summary>The detail §9.6 gives a sparkline whose dates are not one row or one column of this workbook.</summary>
    internal const string UnresolvedDatesDetail =
        "Sparkline not drawn: its points stand at dates, and the range of the dates is not one row or one column "
        + "of a sheet in this workbook.";

    /// <summary>The detail §9.6 gives a sparkline with a date past the calendar.</summary>
    internal const string DateRangeDetail =
        "Sparkline not drawn: its points stand at dates, and one of them is before the year 1 or after the year "
        + "9999.";

    /// <summary>The detail §9.6 gives a sparkline whose shared axis is not known.</summary>
    internal const string SharedAxisDetail =
        "Sparkline not drawn: the sparklines of its group share one axis, and the values of another one of them "
        + "could not be read, so where the axis ends is not known.";

    /// <summary>
    /// Reports one sheet's sparklines and returns the ones that are drawn.
    /// </summary>
    /// <param name="sheet">The sheet whose <see cref="Sheet.SparklineGroups"/> are walked.</param>
    /// <param name="sheets">
    /// The workbook's sheets, for a qualified <c>xm:f</c>'s target.
    /// </param>
    /// <param name="report">The run accumulator; §9.6's occurrences land here.</param>
    /// <param name="activeTab">The <see cref="Sheet.Index"/> of the workbook's active sheet.</param>
    /// <returns>The drawable sparklines, in the document order their groups were read in.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<SparklineCell> Plan(
        Sheet sheet,
        IReadOnlyList<Sheet> sheets,
        ReportBuilder report,
        int activeTab = 0)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(report);

        if (!sheet.PrintsCellFills)
        {
            foreach (SparklineGroup group in sheet.SparklineGroups)
            {
                foreach (Sparkline sparkline in group.Sparklines)
                {
                    Report(report, group.Type, FeatureStatus.Skipped, ReportLocation.ForCell(sheet.Name, sparkline.Host.ToA1()), NotPrintedDetail);
                }
            }

            return [];
        }

        var drawn = new List<SparklineCell>();
        var lookup = new SparklineValues(sheet, sheets, activeTab);
        long cells = 0;
        foreach (SparklineGroup group in sheet.SparklineGroups)
        {
            var points = new List<(Sparkline Sparkline, SparklineSeries Series)>();
            bool sharesAxis = group.Type != SparklineType.Stacked
                && (group.MinAxis == SparklineAxisEnd.Group || group.MaxAxis == SparklineAxisEnd.Group);
            bool axisKnown = true;
            foreach (Sparkline sparkline in group.Sparklines)
            {
                SparklineSeries? series = null;
                string? refusal = Refusal(sparkline, ref cells);
                if (refusal is null)
                {
                    series = lookup.Of(group, sparkline, out refusal);
                }

                if (series is null)
                {
                    Report(refusal ?? UnresolvedRangeDetail, sparkline);

                    // Measured: a sparkline whose reference is broken adds nothing to the axis the others share.
                    axisKnown &= sparkline.Formula.Contains("#REF!", StringComparison.Ordinal);
                    continue;
                }

                points.Add((sparkline, series));
            }

            (double, double)? shared = sharesAxis ? Extent(points, TakesInZero(group, points, lookup)) : null;
            foreach ((Sparkline sparkline, SparklineSeries series) in points)
            {
                if (sharesAxis && !axisKnown)
                {
                    Report(SharedAxisDetail, sparkline);
                    continue;
                }

                var scale = SparklineScale.Of(group, series.Extent, shared);
                if (scale is { IsFinite: false })
                {
                    Report(SpanOverflowDetail, sparkline);
                    continue;
                }

                // §9.3: a sparkline whose every value is empty "draws nothing and is still
                // reported". It is approximated and counted, like any other drawn one — the reader
                // learns the file states a sparkline and the page shows none, which is the fact the
                // report owes them. SparklinePlot returns no ops for it.
                SparklineLayer.Report(
                    report,
                    group.Type,
                    FeatureStatus.Approximated,
                    ReportLocation.ForCell(sheet.Name, sparkline.Host.ToA1()),
                    ApproximatedDetail);
                drawn.Add(new SparklineCell(sparkline.Host, group, series, scale));
            }

            void Report(string detail, Sparkline sparkline) => SparklineLayer.Report(
                report,
                group.Type,
                FeatureStatus.Unsupported,
                ReportLocation.ForCell(sheet.Name, sparkline.Host.ToA1()),
                detail);
        }

        return drawn;
    }

    /// <summary>What §9.6 refuses before a cell of the range is read, or null.</summary>
    /// <param name="sparkline">The sparkline.</param>
    /// <param name="cells">How many cells the sheet's sparklines have named so far.</param>
    /// <remarks>A whole column costs the file twelve characters, so the cells are counted before one is read.</remarks>
    private static string? Refusal(Sparkline sparkline, ref long cells)
    {
        if (sparkline.Source is not CellRange source)
        {
            return UnresolvedRangeDetail;
        }

        long rows = 1L + source.To.Row1 - source.From.Row1;
        long columns = 1L + source.To.Col1 - source.From.Col1;
        if (rows > 1 && columns > 1)
        {
            return BlockRangeDetail;
        }

        if (cells + (rows * columns) > MaxCells)
        {
            return TooManyCellsDetail;
        }

        cells += rows * columns;
        return null;
    }

    /// <summary>Whether zero counts among the values of a group that shares one end of its axis.</summary>
    /// <remarks>
    /// §9.4, measured. Excel looks for the shared end while it opens the workbook, when the cells of a sheet
    /// that it loads later are still blank, and a blank one can count as zero. What it reads afterwards widens
    /// the axis and does not narrow it, unless the group shares both ends. Its own export has the zero, and so
    /// has its screen until one of the values is changed.
    /// </remarks>
    private static bool TakesInZero(
        SparklineGroup group,
        IReadOnlyList<(Sparkline Sparkline, SparklineSeries Series)> points,
        SparklineValues lookup) =>
        group.EmptyCells == SparklineEmptyCells.Zero
        && (group.MinAxis == SparklineAxisEnd.Group) != (group.MaxAxis == SparklineAxisEnd.Group)
        && points.Any(point => lookup.AreBlankAtFirst(group, point.Sparkline));

    /// <summary>The lowest and the highest value of all sparklines of a group, or null when none has one.</summary>
    /// <param name="points">The sparklines and what they draw.</param>
    /// <param name="zero">Whether zero counts among the values (<see cref="TakesInZero"/>).</param>
    private static (double Low, double High)? Extent(
        IEnumerable<(Sparkline Sparkline, SparklineSeries Series)> points,
        bool zero)
    {
        (double Low, double High)? all = zero ? (0d, 0d) : null;
        foreach ((_, SparklineSeries series) in points)
        {
            if (series.Extent is (double low, double high))
            {
                all = all is (double lowest, double highest)
                    ? (Math.Min(lowest, low), Math.Max(highest, high))
                    : (low, high);
            }
        }

        return all;
    }

    /// <summary>Records one occurrence against the feature §9.6's table gives a group's type.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="type">The group's <c>@type</c>.</param>
    /// <param name="status">The status to record.</param>
    /// <param name="location">The sparkline's host cell.</param>
    /// <param name="detail">FS-09 §3's detail text.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="type"/> is not one of §9.1's three values.
    /// </exception>
    /// <remarks>
    /// A dispatch with the ids written out, and not a <c>SparklineType → string</c> lookup, for the
    /// reason <see cref="CfFeatures"/> gives at length: RENDLIO003 (FS-00 §9) wants a renamed
    /// registry entry to break its use sites at the next build, and only a constant reference does
    /// that. So the constants stay written out and the status, location and detail travel.
    /// </remarks>
    internal static void Report(
        ReportBuilder report,
        SparklineType type,
        FeatureStatus status,
        ReportLocation location,
        string detail)
    {
        ArgumentNullException.ThrowIfNull(report);

        switch (type)
        {
            case SparklineType.Line:
                Add(Features.F_CF_SparklineLine);
                break;

            case SparklineType.Column:
                Add(Features.F_CF_SparklineColumn);
                break;

            case SparklineType.Stacked:
                Add(Features.F_CF_SparklineWinloss);
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(type),
                    type,
                    "Not one of FS-04 §9.1's three ST_SparklineType values.");
        }

        void Add([FeatureId] string featureId) => report.Add(featureId, status, location, detail);
    }
}
