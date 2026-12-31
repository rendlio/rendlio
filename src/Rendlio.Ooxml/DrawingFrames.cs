using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-03 §14's report pass: one <c>features[]</c> occurrence for every anchored frame of a kind
/// layer 7 does not draw, so that nothing a workbook draws is absent from its report (FS-00 §7).
/// </summary>
/// <remarks>
/// <para><b>Why this exists, and why it is a pass of its own.</b> Layer 7 of FS-03 §12 draws the
/// four kinds RE-1162 phases 4a and 5 landed — an autoshape, a text box and its body, a connector
/// and a group — and the picture RE-1248 landed, and no others, so every frame of a kind it does
/// not claim — SmartArt, a form control — is anchored by the file and missing from the output.
/// Those are the kinds this pass still reports, and only those: a kind layer 7 draws reports itself
/// at the moment of drawing (FS-19 §11) and falls through the switch below.
/// Until RE-784 there was not even an id to say so with — the registry named a raster needing
/// transcode, a metafile and an embedded object's cached image, and named neither a picture's
/// presence nor DrawingML geometry at all. RE-784 minted the seven rows (FS-01 §2.1's
/// <c>F-IMG-picture</c> and FS-03 §14's six <c>F-LAY-*</c>) and deliberately emitted none of them;
/// this type is the emitter, which is what turns those rows from a registry fact into a sentence in
/// the report. <c>docs/RUBRIC.md</c> §8 states the same requirement as a gate: a tag beyond the
/// release under test must appear in <c>features[]</c> with a status that is not <c>rendered</c>
/// and a count of at least one.</para>
/// <para><b>Driven from the model, not from the part graph</b> — which is the whole reason it runs
/// where it does. <see cref="MediaParts"/> and <see cref="DetectOnlyParts"/> are handed a graph
/// before any part is read, so the only location they can give is an OPC part name; a frame is on
/// the model, and the model knows the sheet it sits on and the cell its anchor hangs off. FS-09
/// §2's location is <c>(sheet, ref, objectId)</c> and a frame can fill all three: the sheet name,
/// the anchor's top-left cell in A1, and <c>xdr:cNvPr/@name</c>. That is the difference between
/// "this package contains a diagram" and "the diagram on Summary at B2 is not drawn", and it is why
/// this pass is after MODEL rather than beside the three package-level ones.</para>
/// <para><b>One occurrence per frame.</b> Two frames are two objects on the page and two losses, so
/// they are two occurrences — unlike <see cref="MediaParts"/>, whose subject is the part and which
/// reports a part two drawings reach once. An anchor with no <c>xdr:from</c> — an
/// <c>xdr:absoluteAnchor</c>, or a cell anchor whose corner the file omitted — has no cell to name,
/// and the location then carries the sheet and the frame name alone rather than a cell the file
/// never gave it. <see cref="Locate"/> is that composition, and layer 7 uses it too.</para>
/// <para><b>A hidden frame is <see cref="FeatureStatus.Skipped"/>, not
/// <see cref="FeatureStatus.Unsupported"/>.</b> FS-03 <b>OPEN-50</b> implemented "a hidden frame
/// covers no cell", so it extends nothing and Excel does not show it; a frame the engine would not
/// have printed anyway is present but outside conversion semantics, which is what FS-09 §7 reserves
/// <c>skipped</c> for, and reporting it <c>unsupported</c> would take a workbook whose only drawing
/// is hidden to exit 2 for a loss it did not suffer.</para>
/// <para><b>What this pass does not report, and why each silence is a decision.</b> A frame whose
/// graphic is a <b>chart</b> is FS-05 §12's: that section already emits W4021 and a per-construct
/// entry for it, and a second entry here would double every construct's count (
/// <see cref="ReportBuilder.Add"/> aggregates by id and status). The <b>anchor location</b> those
/// chart entries would gain from this pass is FS-05 <b>OPEN-13</b>: §12 runs before the model
/// exists, and moving it after would lose the chart rows for a workbook whose sheets fail to parse.
/// An <c>xdr:graphicFrame</c> whose <c>@uri</c> is neither chart nor diagram, an
/// <c>xdr:contentPart</c> and a <see cref="DrawingFrameKind.Unknown"/> anchor have no
/// <c>F-LAY-*</c> row at all — FS-03 §14 says so in as many words and names RE-1228 as the front
/// that decides them with FS-19 — so this pass leaves them where §14 put them rather than minting a
/// seventh id by implication. And the frames of a <b>chartsheet</b>'s drawing are not this pass's
/// either: FS-03 §4.3 decides every one of them at the moment it lays the chartsheet's page out —
/// the one chart frame it draws, and an <c>F-LAY-chartsheet</c> occurrence for each frame it does
/// not — so a second sentence here would name one frame twice under two ids.</para>
/// <para><b>No new warning code.</b> FS-00 §15 rule 2 bans inventing one, and the occurrences carry
/// the report: a reader filters <c>features[]</c> on the id, and <c>unsupported</c> is already
/// exit 2 (FS-09 §4). FS-05's W4021 is the one W-code beside this pass, and it is not this pass's
/// either.</para>
/// <para><b>Pictures left this pass with RE-1248.</b> Until then it recorded one
/// <c>F-IMG-picture</c> occurrence for every anchored <c>xdr:pic</c>, worded off
/// <see cref="DrawingFrame.Source"/>. Layer 7 now draws a picture, so FS-19 §11's rule moves the
/// whole kind out: <c>Rendlio.Layout.PictureFramePainter</c> records every picture's occurrence at
/// the moment it decides — drawn, approximated, not printed, hidden or byteless, the last in the
/// same three wordings this pass used to choose between — and a diagnose reaches the same decision
/// through <c>DrawingLayer.Classify</c>, so neither verb loses the sentence. FS-01 §2.1's
/// <b>W4106</b> for a dangling <c>@r:embed</c> is unchanged and is still the images module's.</para>
/// </remarks>
public static class DrawingFrames
{
    private const string SmartArtDetail =
        "A SmartArt diagram frame is present and nothing is drawn in its anchor rectangle (FS-03 "
        + "§14). The diagram's own parts are recorded and never opened (FS-01 §2.4), and layer 7 of "
        + "FS-03 §12 paints no SmartArt diagram at this milestone, so the area it occupies is left "
        + "as the sheet beneath it renders.";

    private const string SlicerDetail =
        "A slicer or a timeline is present and is not drawn (FS-03 §14): its buttons are absent from the "
        + "page, and so is the text box that the file holds in its place for programs that know "
        + "neither. The table or the pivot table it filters is printed as it is filtered.";

    private const string FormControlDetail =
        "A native form control — a button, a check box, a list box — is present and is not drawn "
        + "(FS-03 §14): layer 7 of FS-03 §12 paints no form control at this milestone. Excel prints it, so "
        + "this is a visible loss rather than a screen-only one.";

    private const string AbsentFormControlDetail =
        "A native form control — a button, a check box, a list box — is present and set not to print, as "
        + "Excel sets every button, or it is hidden (FS-03 §14). A faithful absence.";

    private const string OtherDetail =
        "A frame is present whose content is neither a picture, a shape, a chart, a diagram nor a "
        + "slicer, such as a drawing by hand, and nothing is drawn in its place (FS-03 §14).";

    private const string HiddenDetail =
        "The frame is hidden (xdr:cNvPr/@hidden) or set not to print (xdr:clientData/@fPrintsWithSheet), so "
        + "Excel does not print it and FS-03 OPEN-50 gives it "
        + "no cell coverage and no contribution to the printed extent. Nothing is drawn for it at "
        + "this milestone either, which is why it is recorded — but a frame that would not have "
        + "printed is not a fidelity loss, so this is skipped rather than unsupported.";

    /// <summary>
    /// Reports every anchored frame on every sheet of a finished model.
    /// </summary>
    /// <param name="workbook">The model, with each sheet's drawing part already read into it.</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <remarks>
    /// Idempotent per model, not per call, exactly as <see cref="MediaParts.Report"/> is: the
    /// pipeline calls it once, after MODEL, and calling it twice for one model would double every
    /// occurrence.
    /// </remarks>
    public static void Report(WorkbookModel workbook, ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(report);

        foreach (Sheet sheet in workbook.Sheets)
        {
            // FS-03 §4.3 owns a chartsheet's frames (this type's remarks).
            if (sheet.Kind == SheetKind.Chartsheet)
            {
                continue;
            }

            foreach (DrawingFrame frame in sheet.Drawings)
            {
                Record(sheet, frame, report);
            }
        }
    }

    /// <summary>
    /// Reports the native form controls one worksheet part declares.
    /// </summary>
    /// <param name="graph">The part graph, from <see cref="OpcPartGraph.Build"/>.</param>
    /// <param name="worksheetPart">The part name of the sheet whose relationships are read.</param>
    /// <param name="sheetName">That sheet's name, for the location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para><b>Off the legacy drawing first.</b> Excel writes a shape for every control there, and it says
    /// whether the control prints: a workbook of Excel 2007 has no <c>ctrlProp</c> part at all, and a button
    /// is set not to print. For a sheet whose legacy drawing holds no control, or could not be read, the
    /// <c>ctrlProp</c> parts are counted that FS-01 §2.4 hands to this layer, one part per control. The
    /// <c>xdr:sp</c> that stands in the drawing part for the control is none of the sheet's frames
    /// (<see cref="SheetObjects.Place"/> leaves it out, FS-03 OPEN-53).</para>
    /// <para><b>Called from the worksheet reader</b> rather than from <see cref="Report"/>, because
    /// this is the one stage that holds both halves of the location at once: the graph knows which
    /// worksheet <em>part</em> declared the relationship, and only the reader knows which sheet
    /// <em>name</em> that part belongs to. Nothing on the model records a sheet's part name, and
    /// putting one there to serve a report location would be model shape landed ahead of the
    /// section that states it (FS-00 §15 rule 2).</para>
    /// </remarks>
    public static void ReportFormControls(
        OpcPartGraph graph,
        string worksheetPart,
        string sheetName,
        ReportBuilder report) =>
        ReportFormControls(graph, worksheetPart, sheetName, forms: [], report);

    /// <summary>The same report for a sheet whose legacy drawing was read.</summary>
    /// <param name="graph">The part graph.</param>
    /// <param name="worksheetPart">The part name of the sheet.</param>
    /// <param name="sheetName">That sheet's name.</param>
    /// <param name="forms">The form controls of its legacy drawing.</param>
    /// <param name="report">The run accumulator.</param>
    internal static void ReportFormControls(
        OpcPartGraph graph,
        string worksheetPart,
        string sheetName,
        IReadOnlyList<LegacyForm> forms,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(worksheetPart);
        ArgumentException.ThrowIfNullOrEmpty(sheetName);
        ArgumentNullException.ThrowIfNull(report);

        foreach (LegacyForm form in forms)
        {
            var where = new ReportLocation(sheetName, null, form.Id);
            if (form.Printed)
            {
                report.Add(Features.F_LAY_FormControl, FeatureStatus.Unsupported, where, FormControlDetail);
            }
            else
            {
                report.Add(Features.F_LAY_FormControl, FeatureStatus.Skipped, where, AbsentFormControlDetail);
            }
        }

        foreach (GraphPart part in forms.Count > 0 ? [] : graph.OfRole(PartRole.FormControl))
        {
            if (!OpcPartName.Comparer.Equals(part.Source, worksheetPart))
            {
                continue;
            }

            // The part name rather than the control's own caption: §2.4 forbids opening the part,
            // so the only name available without reading it is the one the package gives it — the
            // reading FS-01 OPEN-26 takes for W1026 and W1014.
            report.Add(
                Features.F_LAY_FormControl,
                FeatureStatus.Unsupported,
                new ReportLocation(sheetName, null, part.Target),
                FormControlDetail);
        }
    }

    private static void Record(Sheet sheet, DrawingFrame frame, ReportBuilder report)
    {
        ReportLocation where = Locate(sheet, frame);
        FeatureStatus status = IsAbsent(frame) ? FeatureStatus.Skipped : FeatureStatus.Unsupported;

        // Twenty rows would be one lookup table if the registry allowed it: analyzer RENDLIO003
        // (FS-00 §9) accepts only a literal Features.* constant at a ReportBuilder.Add call site,
        // so each arm is written out. What the repetition buys is the property FS-00 §7 wants — a
        // registry row renamed or removed breaks this file at the next build.
        switch (frame.Kind)
        {
            case DrawingFrameKind.Shape:
            case DrawingFrameKind.TextBox:
            case DrawingFrameKind.Connector:
            case DrawingFrameKind.GroupShape:
            case DrawingFrameKind.Picture:
            case DrawingFrameKind.EmbeddedObject:
                // FS-19 §11: "a frame kind layer 7 draws is reported by the layer at the moment of
                // drawing; the pre-render emitter reports only the kinds it does not yet draw, and
                // stops reporting a kind when its rendering child lands." RE-1162 phase 4a is that
                // child for the outlines of the first four — `Rendlio.Layout.ShapeFramePainter`
                // records `F-LAY-shape`, `F-LAY-connector` and `F-LAY-group-shape` at the grade
                // each frame's own rules earn — phase 5 for a text box's body, whose
                // `F-LAY-textbox` the same painter now records for every frame carrying a body that
                // draws, a text box's or an autoshape's (§7), and RE-1248 for a picture, whose
                // `F-IMG-picture` `Rendlio.Layout.PictureFramePainter` records for every picture,
                // the hidden and the byteless included. Reporting any of them here too would double
                // it, and a diagnose, which runs no layer 7, takes the same rows from the painters'
                // own grades (FS-09 §5).
                break;

            case DrawingFrameKind.GraphicFrame when frame.Graphic == GraphicFrameContent.SmartArt:
                report.Add(Features.F_LAY_Smartart, status, where, Detail(frame));
                break;

            case DrawingFrameKind.GraphicFrame when frame.Graphic == GraphicFrameContent.Slicer:
                report.Add(Features.F_LAY_Slicer, status, where, Detail(frame));
                break;

            case DrawingFrameKind.GraphicFrame when frame.Graphic == GraphicFrameContent.Other:
            case DrawingFrameKind.ContentPart:
                report.Add(Features.F_LAY_Shape, status, where, IsAbsent(frame) ? HiddenDetail : OtherDetail);
                break;

            case DrawingFrameKind.GraphicFrame:
            case DrawingFrameKind.Unknown:
            default:
                // Named rather than left to an unwritten default, so the silence is on the record
                // as FS-03 §14's decision and not as one this switch forgot: a chart frame is
                // FS-05 §12's and is already reported there, and an anchor with no content child, or
                // with one the schema does not know, holds nothing that Excel draws.
                break;
        }
    }

    /// <summary>Whether Excel does not print the frame either.</summary>
    private static bool IsAbsent(DrawingFrame frame) => frame.Hidden || !frame.PrintsWithSheet;

    private static string Detail(DrawingFrame frame) => IsAbsent(frame) ? HiddenDetail : frame.Kind switch
    {
        // No arm for Shape, TextBox, Connector, GroupShape or Picture, and none is reachable: the
        // switch in `Record` publishes no detail for the five kinds layer 7 draws (FS-19 §11), so
        // this is called only where its result is spent. Their strings went with the rows — a
        // picture's three byte-source wordings to Rendlio.Layout.PictureFramePainter, which chooses
        // between them off the same DrawingFrame.Source.
        _ => frame.Graphic == GraphicFrameContent.Slicer ? SlicerDetail : SmartArtDetail,
    };

    /// <summary>
    /// Every picture one anchored frame puts on the page: the frame itself when it is an
    /// <c>xdr:pic</c>, or the pictures standing in a group, through every nested group, in document
    /// order.
    /// </summary>
    /// <param name="frame">The anchored frame.</param>
    /// <returns>
    /// The pictures as frames. One a group holds stands on that group's anchor
    /// (<see cref="GroupMember.AsPicture"/>), so <see cref="Locate"/> names the group's cell and the
    /// picture's own name.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>Hidden pictures are listed and marked.</b> A picture is hidden when it says so or when a group
    /// around it does, and the caller decides what that means: the images module opens no hidden
    /// picture's part and still counts the part as spoken for.
    /// </para>
    /// <para>The depth is the reader's own recursion, under FS-12 §4's element-depth cap.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    public static IEnumerable<DrawingFrame> Pictures(DrawingFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        return frame switch
        {
            { Kind: DrawingFrameKind.Picture or DrawingFrameKind.EmbeddedObject } => [frame],
            { Content: GroupContent group } => Members(group, frame, frame.Hidden),
            _ => [],
        };

        static IEnumerable<DrawingFrame> Members(GroupContent group, DrawingFrame anchored, bool hidden)
        {
            foreach (GroupMember member in group.Members)
            {
                if (member.AsPicture(anchored) is { } picture)
                {
                    yield return hidden ? picture with { Hidden = true } : picture;
                }
                else if (member.Content is GroupContent nested)
                {
                    foreach (DrawingFrame inner in Members(nested, anchored, hidden || member.Hidden))
                    {
                        yield return inner;
                    }
                }
            }
        }
    }

    /// <summary>
    /// FS-09 §2's location for one anchored frame: the sheet name, the anchor's top-left cell in
    /// A1 where the anchor states one, and <c>xdr:cNvPr/@name</c>.
    /// </summary>
    /// <param name="sheet">The sheet the frame is anchored on.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>The location; never <see langword="null"/>, because the sheet name is always there.</returns>
    /// <exception cref="ArgumentNullException">Either argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// <b>The <c>ref</c> is the anchor's corner and never the resolved rectangle</b> (FS-03 §14):
    /// the corner is exact and needs no grid metrics, and §4.2(e) is where the rectangle is spent.
    /// An <c>xdr:absoluteAnchor</c> — and a cell anchor whose corner the file omitted — states no
    /// cell and contributes none rather than being given <c>A1</c>, a position the file never gave
    /// it.
    /// </para>
    /// <para>
    /// <b>Public because layer 7 composes it too.</b> <c>Rendlio.Layout.DrawingLayer</c> hands a
    /// painter the location its occurrences are written at, and it has to be the same one this
    /// pass's entries carry — a chart the report flags and a chart a painter approximates naming
    /// two different places would be one frame with two identities in one report.
    /// </para>
    /// </remarks>
    public static ReportLocation Locate(Sheet sheet, DrawingFrame frame)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(frame);

        string? reference = frame.Anchor.From is { } from && new CellRef(from.Row1, from.Col1).IsAddressable
            ? new CellRef(from.Row1, from.Col1).ToA1()
            : null;

        return new ReportLocation(sheet.Name, reference, frame.Name);
    }
}
