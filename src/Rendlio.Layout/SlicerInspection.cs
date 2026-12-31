using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// What a diagnose says of the slicers and timelines of a workbook (FS-03 §14.2): what a conversion would, but for the
/// two things that only a page can tell, the scale of its sheet and how many buttons fit.
/// </summary>
/// <remarks>One instance for a run, asked one sheet after the other.</remarks>
public sealed class SlicerInspection
{
    private readonly SlicerFrames _frames;
    private readonly ReportBuilder _report;

    private SlicerInspection(SlicerFrames frames, ReportBuilder report)
    {
        _frames = frames;
        _report = report;
    }

    /// <summary>The pass for one run.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="styles">Its styles.</param>
    /// <param name="culture">The run's culture, in which the texts of the items are written.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="governor">The run's governor: the rows of the tables are read under it.</param>
    /// <returns>The pass, which has looked at nothing yet.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static SlicerInspection Create(
        WorkbookModel workbook,
        StyleTable styles,
        CultureSpec culture,
        ReportBuilder report,
        ResourceGovernor governor)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(governor);

        var items = new SlicerItems(workbook, styles, culture, regional: null, governor);
        return new SlicerInspection(new SlicerFrames(workbook, styles, items, texts: null), report);
    }

    /// <summary>Records the slicers and timelines of one sheet.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The host cancelled the run while a table was read.</exception>
    /// <exception cref="ResourceLimitException">A limit of the run was passed while a table was read.</exception>
    public void Classify(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        // The frames of a chartsheet are recorded with the chartsheet (FS-03 §4.3).
        if (sheet.Kind == SheetKind.Chartsheet)
        {
            return;
        }

        foreach (DrawingFrame frame in sheet.Drawings)
        {
            if (!SlicerFrames.Draws(frame))
            {
                continue;
            }

            ReportLocation where = DrawingFrames.Locate(sheet, frame);
            if (frame.Hidden)
            {
                SlicerFrames.Skip(frame, where, _report, ShapeFrameSkip.Hidden);
            }
            else if (!AnchorGeometry.StatesRectangle(frame.Anchor))
            {
                SlicerFrames.Skip(frame, where, _report, ShapeFrameSkip.NoRectangle);
            }
            else if (AnchorGeometry.FlatSides(frame.Anchor) is not (false, false))
            {
                SlicerFrames.Skip(frame, where, _report, ShapeFrameSkip.NoArea);
            }
            else
            {
                _frames.Grade(frame, where, _report);
            }
        }
    }
}
