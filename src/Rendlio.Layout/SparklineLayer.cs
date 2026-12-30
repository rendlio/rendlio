using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One sparkline that will be drawn: its host cell, the options it inherits from its group, and the
/// points FS-04 §9.3 read for it.
/// </summary>
/// <remarks>
/// Only a <em>drawable</em> sparkline reaches this record. <see cref="SparklineLayer"/> has already
/// reported the ones §9.6 refuses, so a paint site holding one of these never has to re-decide
/// whether to draw it — it asks <see cref="SparklinePlot.Build"/> for the ops and places them.
/// </remarks>
/// <param name="Host">The cell the sparkline is drawn in (§9.1's <c>xm:sqref</c>).</param>
/// <param name="Group">The group whose attributes and colours it shares.</param>
/// <param name="Values">Its points in reading order, null for an empty one (§9.3).</param>
internal sealed record SparklineCell(
    CellRef Host,
    SparklineGroup Group,
    IReadOnlyList<double?> Values);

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
/// <para><b>Two callers, one pass.</b> A conversion reaches this front from <c>LayoutEngine</c>'s
/// first pass; a <c>diagnose</c> reaches it through <see cref="Classify"/> (FS-09 §5). One sheet
/// earns the same occurrences from either, because nothing decided here reads a rectangle, a page
/// or a sheet selection — which sheets a caller hands over is its own affair, and the two differ
/// there and nowhere else (FS-03 §4.3's selection for one; every sheet for the other, which takes
/// no <c>--sheets</c>). That is the property FS-09 §4's ladder needs: exit 2 is "this file contains
/// content Rendlio Sheets would not fully render", so a workbook whose only unsupported construct
/// is a sparkline has to reach that rung from either verb, and two verbs disagreeing about one file
/// is the silence FS-00 §7 calls a defect.</para>
/// </remarks>
public static class SparklineLayer
{
    /// <summary>
    /// The detail §9.6 gives every sparkline <see cref="Plan"/> hands to the page. One string for the
    /// whole aggregate, because FS-09 keeps the first non-null detail per (feature, status) and a
    /// per-site wording would make which one the report shows depend on read order.
    /// </summary>
    internal const string ApproximatedDetail =
        "Sparkline drawn as lines and shapes, where Excel prints a picture at 200 dots per inch "
        + "(FS-04 §9.4): the marks are Excel's to within one of those dots, and their edges are sharper.";

    /// <summary>The detail §9.6 gives a sparkline whose values are too far apart to be subtracted.</summary>
    internal const string SpanOverflowDetail =
        "Sparkline not drawn: its lowest and its highest value are further apart than a number can hold, "
        + "so no mark can be placed (FS-04 §9.4).";

    /// <summary>The detail §9.6 gives a sparkline whose <c>xm:f</c> does not resolve.</summary>
    internal const string UnresolvedRangeDetail =
        "Sparkline not drawn: its xm:f is not a single optionally sheet-qualified rectangle, or "
        + "names a sheet this workbook does not hold, so FS-04 §9.1 does not resolve it to a range. "
        + "The formula is parsed as a reference and never evaluated (ADR-002).";

    /// <summary>The detail §9.6 gives a sparkline whose range is more than one row and one column.</summary>
    internal const string BlockRangeDetail =
        "Sparkline not drawn: its data range is several rows and several columns. Excel does not open a "
        + "workbook that states one (FS-04 §9.1).";

    /// <summary>How many cells the sparklines of one sheet may name together: as many as one column has.</summary>
    /// <remarks>
    /// The longest range Excel takes is a column, and a file states it in twelve characters. Every point is
    /// a mark on the page, of up to a kilobyte while the page is made.
    /// </remarks>
    internal const int MaxCells = 1_048_576;

    /// <summary>The detail §9.6 gives a sparkline past <see cref="MaxCells"/>.</summary>
    internal const string TooManyCellsDetail =
        "Sparkline not drawn: with its data range the sparklines of the sheet name more than 1,048,576 "
        + "cells, which is as many as one column has (FS-04 §9.7).";

    /// <summary>The detail §9.6 gives a sparkline whose group states an option this milestone does not read.</summary>
    internal const string UnreadOptionsDetail =
        "Sparkline not drawn: its group states an axis or direction option FS-04 §9.1 does not read "
        + "— a @minAxisType/@maxAxisType other than individual, @manualMin/@manualMax, @dateAxis, "
        + "or @rightToLeft (FS-04 Opens 35–37). Drawing it would place marks against an axis or a "
        + "direction the file states and the geometry ignores.";

    /// <summary>
    /// FS-09 §5's diagnose reading of <see cref="Plan"/>: report one sheet's sparklines, and keep
    /// none of them.
    /// </summary>
    /// <param name="sheet">The sheet whose <see cref="Sheet.SparklineGroups"/> are walked.</param>
    /// <param name="sheets">
    /// The workbook's sheets, for a qualified <c>xm:f</c>'s target — see
    /// <see cref="SparklineValues.Of"/> on why a list and not a <c>WorkbookModel</c>.
    /// </param>
    /// <param name="report">The run accumulator; §9.6's occurrences land here.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// The one member of this front a project outside <c>Rendlio.Layout</c> can reach, and it hands
    /// back nothing by decision rather than for want of a caller: <see cref="SparklineCell"/> is the
    /// input to FS-03 §12 layer 4's paint site, and a pipeline that paginates nothing has no page to
    /// place a mark on. What a diagnose wants is what <see cref="Plan"/> put in the report on the way
    /// past, which FS-04 §9.6 makes the whole of what this section owes a reader.
    /// </remarks>
    public static void Classify(Sheet sheet, IReadOnlyList<Sheet> sheets, ReportBuilder report)
    {
        _ = Plan(sheet, sheets, report);
    }

    /// <summary>
    /// Reports one sheet's sparklines and returns the ones that are drawn.
    /// </summary>
    /// <param name="sheet">The sheet whose <see cref="Sheet.SparklineGroups"/> are walked.</param>
    /// <param name="sheets">
    /// The workbook's sheets, for a qualified <c>xm:f</c>'s target — see
    /// <see cref="SparklineValues.Of"/> on why a list and not a <c>WorkbookModel</c>.
    /// </param>
    /// <param name="report">The run accumulator; §9.6's occurrences land here.</param>
    /// <returns>The drawable sparklines, in the document order their groups were read in.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<SparklineCell> Plan(
        Sheet sheet,
        IReadOnlyList<Sheet> sheets,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(report);

        var drawn = new List<SparklineCell>();
        long read = 0;
        foreach (SparklineGroup group in sheet.SparklineGroups)
        {
            foreach (Sparkline sparkline in group.Sparklines)
            {
                var location = ReportLocation.ForCell(sheet.Name, sparkline.Host.ToA1());

                // The group's unread options are tested before the range, because they refuse the
                // sparkline whatever its range resolves to — and reporting the range instead would
                // name a cause the reader could fix without changing the outcome.
                if (group.StatesUnreadOptions)
                {
                    Report(report, group.Type, FeatureStatus.Unsupported, location, UnreadOptionsDetail);
                    continue;
                }

                // Before a cell of the range is read: a whole column costs the file twelve characters.
                if (sparkline.Source is CellRange source)
                {
                    long rows = 1L + source.To.Row1 - source.From.Row1;
                    long columns = 1L + source.To.Col1 - source.From.Col1;
                    if (rows > 1 && columns > 1)
                    {
                        Report(report, group.Type, FeatureStatus.Unsupported, location, BlockRangeDetail);
                        continue;
                    }

                    if (read + (rows * columns) > MaxCells)
                    {
                        Report(report, group.Type, FeatureStatus.Unsupported, location, TooManyCellsDetail);
                        continue;
                    }

                    read += rows * columns;
                }

                IReadOnlyList<double?>? values = SparklineValues.Of(sparkline, sheet, sheets);
                if (values is null)
                {
                    Report(report, group.Type, FeatureStatus.Unsupported, location, UnresolvedRangeDetail);
                    continue;
                }

                if (!SparklinePlot.Fits(group, values))
                {
                    Report(report, group.Type, FeatureStatus.Unsupported, location, SpanOverflowDetail);
                    continue;
                }

                // §9.3: a sparkline whose every value is empty "draws nothing and is still
                // reported". It is approximated and counted, like any other drawn one — the reader
                // learns the file states a sparkline and the page shows none, which is the fact the
                // report owes them. SparklinePlot returns no ops for it.
                Report(report, group.Type, FeatureStatus.Approximated, location, ApproximatedDetail);
                drawn.Add(new SparklineCell(sparkline.Host, group, values));
            }
        }

        return drawn;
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
