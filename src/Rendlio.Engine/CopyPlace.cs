using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// Where a chart or a shape stands that shows a copy of cells (FS-11 §3.6), for the report on one that has to keep it.
/// </summary>
/// <param name="Sheet">The sheet.</param>
/// <param name="Frame">The frame on that sheet, that of the group for what stands in one.</param>
/// <param name="Prints">Whether it is printed at all.</param>
internal sealed record CopyPlace(Sheet Sheet, DrawingFrame Frame, bool Prints)
{
    /// <summary>One sentence for all of them: the report keeps the first.</summary>
    private const string KeptDetail =
        "A chart or a shape shows cells that are not looked up here (FS-11 \u00a73.6). It keeps the copy "
        + "of them that the file holds, which can be older than the results.";

    /// <summary>The place of a frame.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="frame">The frame.</param>
    internal static CopyPlace Of(Sheet sheet, DrawingFrame frame) => new(sheet, frame, !frame.Hidden && frame.PrintsWithSheet);

    /// <summary>The places of the charts of a workbook, by the name of their part.</summary>
    /// <param name="workbook">The workbook.</param>
    internal static ILookup<string, CopyPlace> OfCharts(WorkbookModel workbook)
    {
        List<(string Part, CopyPlace Place)> charts = [];
        foreach (Sheet sheet in workbook.Sheets)
        {
            foreach (DrawingFrame frame in sheet.Drawings)
            {
                Visit(frame.ChartPartName, frame.Content, Of(sheet, frame));
            }
        }

        return charts.ToLookup(static chart => chart.Part, static chart => chart.Place, OpcPartName.Comparer);

        void Visit(string? part, DrawingContent? content, CopyPlace place)
        {
            if (part is not null)
            {
                charts.Add((part, place));
            }

            foreach (GroupMember member in (content as GroupContent)?.Members ?? [])
            {
                Visit(member.ChartPartName, member.Content, place.Inside(member));
            }
        }
    }

    /// <summary>The place of a member of the group that stands here.</summary>
    /// <param name="member">The member.</param>
    internal CopyPlace Inside(GroupMember member) => this with { Prints = Prints && !member.Hidden };

    /// <summary>Says that the copy stays, and that it is not known to be what Excel shows.</summary>
    /// <param name="report">The run's report.</param>
    internal void ReportKept(ReportBuilder report)
    {
        if (Prints)
        {
            report.Add(Features.F_REC_ProfileViolation, FeatureStatus.Unsupported, DrawingFrames.Locate(Sheet, Frame), KeptDetail);
        }
    }
}
