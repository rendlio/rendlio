using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §14.3: an embedded object, an ActiveX control or a picture of the legacy drawing, drawn as Excel
/// prints it: the fill, the picture that shows the object, and the line over it.
/// </summary>
/// <remarks>
/// <b>The object itself is never opened.</b> The program that made it left a picture of it in the workbook,
/// and that is what Excel prints too. The picture is nearly always a metafile, which Rendlio Sheets does not
/// draw (FS-01 §2.1); then the box is drawn without it, and the object is reported as not rendered.
/// </remarks>
internal static class EmbeddedObjectPainter
{
    private const string RenderedDetail =
        "FS-03 §14.3: the embedded object, the control or the picture of the legacy drawing is drawn as Excel "
        + "prints it: its fill, the picture that the workbook keeps of it, and its line.";

    private const string ApproximatedDetail =
        "FS-03 §14.3: the embedded object, the control or the picture of the legacy drawing is drawn, but a "
        + "detail of its box or its picture is not reproduced, such as a gradient, a dashed line or a shadow. "
        + "W3023 names what is missing of each.";

    private const string LostDetail =
        "FS-03 §14.3: Excel prints a picture for this embedded object, control or picture of the legacy "
        + "drawing, and it is missing from the page. Its fill and its line are drawn where it has any and its "
        + "place is known. The picture is a metafile (W4102), or the workbook does not hold it or it cannot be "
        + "read, or nothing that is read here says where the object stands.";

    private const string AbsentDetail =
        "FS-03 §14.3: the embedded object, the control or the picture of the legacy drawing prints nothing, in "
        + "Excel as here: it is hidden or set not to print, or no shape or no picture shows it. A faithful "
        + "absence, so this is skipped rather than unsupported.";

    /// <summary>Whether this arm draws frames of one kind.</summary>
    /// <param name="kind">The frame's kind.</param>
    /// <returns><see langword="true"/> for <see cref="DrawingFrameKind.EmbeddedObject"/>.</returns>
    internal static bool Draws(DrawingFrameKind kind) => kind == DrawingFrameKind.EmbeddedObject;

    /// <summary>Plans one object whose rectangle has an area, recording the occurrence it owes.</summary>
    /// <param name="frame">The object, not hidden.</param>
    /// <param name="rect">Its rectangle in sheet points.</param>
    /// <param name="where">Its location.</param>
    /// <param name="sources">Where its picture comes from.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The plan, or <see langword="null"/> when nothing is drawn.</returns>
    internal static IChartFramePlan? Plan(
        DrawingFrame frame,
        IrRect rect,
        ReportLocation where,
        PictureSources sources,
        ReportBuilder report)
    {
        if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Skipped, where, AbsentDetail);
            return null;
        }

        PictureFramePlan? picture = null;
        bool lost = false;
        if (frame.Source != PictureSource.None)
        {
            if (PictureFramePainter.Payload(frame, sources) is not { } image)
            {
                lost = true;
            }
            else if (PictureFramePainter.Cropped(frame.Crop) is not { } crop || PictureWindow.LeavesAPixel(crop, image))
            {
                picture = PictureFramePainter.Lay(frame, PictureBox.Anchored(frame, rect), image, sources, report);
                lost = picture is null;
            }
        }

        Record(frame, lost, picture is not null, where, report);
        return picture is null && frame.Box is null ? null : new EmbeddedObjectPlan(rect, frame.Box, picture);
    }

    /// <summary>FS-09 §5's diagnose reading of <see cref="Plan"/>: the same occurrence, without a page.</summary>
    /// <param name="frame">The object, not hidden and with a place.</param>
    /// <param name="where">Its location.</param>
    /// <param name="sources">Where its picture comes from.</param>
    /// <param name="report">The run accumulator.</param>
    /// <remarks>Nothing that is graded reads the size of the box, so any will do.</remarks>
    internal static void Grade(DrawingFrame frame, ReportLocation where, PictureSources sources, ReportBuilder report) =>
        _ = Plan(frame, ShapeFramePainter.UnstatedBox, where, sources, report);

    /// <summary>The occurrence an object owes when no rectangle was planned for it.</summary>
    /// <param name="frame">The object.</param>
    /// <param name="where">Its location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="reason">Why there is none.</param>
    internal static void Skip(DrawingFrame frame, ReportLocation where, ReportBuilder report, ShapeFrameSkip reason)
    {
        if (reason == ShapeFrameSkip.NoRectangle && frame.PrintsWithSheet)
        {
            Record(frame, lost: true, drawn: false, where, report);
            return;
        }

        report.Add(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Skipped, where, AbsentDetail);
    }

    private static void Record(DrawingFrame frame, bool lost, bool drawn, ReportLocation where, ReportBuilder report)
    {
        if (frame.Constructs is { Elements.Count: > 0 } constructs && (drawn || frame.Box is not null))
        {
            report.Warn(
                LayoutWarnings.PictureConstructNotApplied,
                LayoutWarnings.Severity(LayoutWarnings.PictureConstructNotApplied),
                [where.ObjectId ?? string.Empty, string.Join(", ", constructs.Elements)],
                where);
            if (!lost)
            {
                report.Add(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Approximated, where, ApproximatedDetail);
                return;
            }
        }

        if (lost)
        {
            report.Warn(
                ParseWarnings.EmbeddedObjectNotRendered,
                WarningSeverity.Warn,
                [where.ObjectId ?? string.Empty],
                where);
            report.Add(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Unsupported, where, LostDetail);
        }
        else if (drawn || frame.Box is not null)
        {
            report.Add(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Rendered, where, RenderedDetail);
        }
        else
        {
            report.Add(Features.F_PARSE_EmbeddedObjects, FeatureStatus.Skipped, where, AbsentDetail);
        }
    }
}

/// <summary>One embedded object layer 7 will draw.</summary>
/// <param name="rect">Its rectangle in sheet points.</param>
/// <param name="box">Its fill and its line, or <see langword="null"/>.</param>
/// <param name="picture">Its picture, or <see langword="null"/>.</param>
internal sealed class EmbeddedObjectPlan(IrRect rect, LegacyBox? box, PictureFramePlan? picture) : IChartFramePlan
{
    /// <summary>How wide Excel draws a line that would be thinner than this on the paper, one without a weight among them.</summary>
    private const double HairlinePt = 0.14;

    /// <summary>The fill and the line this plan draws.</summary>
    internal LegacyBox? Box => box;

    /// <summary>The picture this plan draws.</summary>
    internal PictureFramePlan? Picture => picture;

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        IrRect place = transform.Map(rect);
        var ops = new List<IrOp>();
        if (box?.Fill is { } fill)
        {
            ops.Add(new IrFillRectOp(place, fill.Value));
        }

        if (picture is not null)
        {
            ops.AddRange(picture.Paint(transform, clip));
        }

        if (box?.Line is { } line)
        {
            // Excel puts the whole line outside the rectangle, so that it covers nothing of the picture.
            double width = transform.Scaled(box.LineWidthPt);
            double left = place.X - (width / 2.0);
            double top = place.Y - (width / 2.0);
            double right = place.X + place.W + (width / 2.0);
            double bottom = place.Y + place.H + (width / 2.0);
            ops.Add(new IrStrokePathOp(
                [
                    new('M', [left, top]),
                    new('L', [right, top]),
                    new('L', [right, bottom]),
                    new('L', [left, bottom]),
                    new('Z', []),
                ],
                line.Value,
                Math.Max(width, HairlinePt)));
        }

        return ops;
    }
}
