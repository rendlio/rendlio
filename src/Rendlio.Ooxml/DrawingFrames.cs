using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// FS-03 §14's report pass: one <c>features[]</c> occurrence for every anchored frame a sheet
/// carries, so that nothing a workbook draws is absent from its report (FS-00 §7).
/// </summary>
/// <remarks>
/// <para><b>Why this exists, and why it is a pass of its own.</b> Layer 7 of FS-03 §12 is empty at
/// this milestone: no drawing is painted, so every frame a file anchors is missing from the output.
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
/// "this package contains a picture" and "the logo on Invoice at B2 is not drawn", and it is why
/// this pass is after MODEL rather than beside the three package-level ones.</para>
/// <para><b>One occurrence per frame.</b> Two frames embedding one media part are two pictures on
/// the page and two losses, so they are two occurrences — unlike <see cref="MediaParts"/>, whose
/// subject is the part and which reports a part two drawings embed once. An anchor with no
/// <c>xdr:from</c> — an <c>xdr:absoluteAnchor</c>, or a cell anchor whose corner the file omitted —
/// has no cell to name, and the location then carries the sheet and the frame name alone rather
/// than a cell the file never gave it.</para>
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
/// seventh id by implication. And a drawing on a <b>chartsheet</b> is not read at all
/// (<see cref="Rendlio.Model.Sheet.Drawings"/> is empty for every kind but a worksheet), which is
/// §14's own stated narrowing and lands with §4.3's arm.</para>
/// <para><b>No new warning code.</b> FS-00 §15 rule 2 bans inventing one, and the occurrences carry
/// the report: a reader filters <c>features[]</c> on the id, and <c>unsupported</c> is already
/// exit 2 (FS-09 §4). Two W-codes in this area do fire, neither of them this pass's: FS-05's
/// W4021, unchanged, and FS-01 §2.1's <b>W4106</b> for a picture whose <c>@r:embed</c> the package
/// does not answer — raised by the images module, which is the stage that opens the parts and so
/// the stage that knows. What this pass contributes to that picture is the same
/// <c>F-IMG-picture</c> occurrence every picture earns, with a <c>detail</c> that says which of
/// FS-01 §2.1's three byte sources the frame had.</para>
/// </remarks>
public static class DrawingFrames
{
    private const string PictureDetail =
        "An anchored picture is present and nothing is drawn in its anchor rectangle (FS-01 §2.1, "
        + "FS-03 §14). Layer 7 of FS-03 §12 paints no drawing at this milestone, so the area the "
        + "picture occupies is left as the sheet beneath it renders. This entry is about the "
        + "picture's presence; what its bytes are — a pass-through JPEG or PNG, a raster needing "
        + "transcode, a metafile — is FS-01 §2.1's own row on the media part.";

    private const string DanglingPictureDetail =
        "An anchored picture is present and the package does not hold the bytes it references: "
        + "a:blip/@r:embed resolves to no image part (FS-01 §2.1). Nothing is drawn in its anchor "
        + "rectangle, and unlike a picture whose codec this milestone does not draw, that is the "
        + "final reading rather than a milestone gap — no release can draw bytes the file does not "
        + "carry. W4106 is the warning, located at this same frame.";

    private const string LinkedPictureDetail =
        "An anchored picture is present and links to an image outside the package: a:blip states "
        + "@r:link and no @r:embed, so the package holds no image part for it (FS-01 §2.1). Nothing "
        + "is drawn in its anchor rectangle. Rendlio Sheets reads no file the input does not carry, "
        + "so this is the final reading rather than a milestone gap.";

    private const string ShapeDetail =
        "A DrawingML autoshape is present and nothing is drawn in its anchor rectangle (FS-03 §14). "
        + "Layer 7 of FS-03 §12 paints no drawing at this milestone, so the area the shape occupies "
        + "is left as the sheet beneath it renders.";

    private const string TextBoxDetail =
        "A DrawingML text box is present and neither its outline nor its text is drawn (FS-03 §14). "
        + "Layer 7 of FS-03 §12 paints no drawing at this milestone, so the area the text box "
        + "occupies is left as the sheet beneath it renders — text a reader can see in Excel is "
        + "absent from the page rather than merely unstyled.";

    private const string ConnectorDetail =
        "A DrawingML connector is present and nothing is drawn in its anchor rectangle (FS-03 §14). "
        + "Layer 7 of FS-03 §12 paints no drawing at this milestone, so the area the connector "
        + "occupies is left as the sheet beneath it renders.";

    private const string GroupShapeDetail =
        "A DrawingML group shape is present and nothing in it is drawn (FS-03 §14). A group is one "
        + "anchored frame however many members it holds — the group's anchor is the only one the "
        + "markup states — so this is one occurrence for the whole group, and layer 7 of FS-03 §12 "
        + "paints none of it at this milestone.";

    private const string SmartArtDetail =
        "A SmartArt diagram frame is present and nothing is drawn in its anchor rectangle (FS-03 "
        + "§14). The diagram's own parts are recorded and never opened (FS-01 §2.4), and layer 7 of "
        + "FS-03 §12 paints no drawing at this milestone, so the area the diagram occupies is left "
        + "as the sheet beneath it renders.";

    private const string FormControlDetail =
        "A native form control — a button, a check box, a list box — is present and is not drawn "
        + "(FS-03 §14). FS-01 §2.4 records the control's properties part and never opens it, and "
        + "layer 7 of FS-03 §12 paints no drawing at this milestone, so the control is absent from "
        + "the page. Excel prints a form control by default, so this is a visible loss rather than "
        + "a screen-only one.";

    private const string HiddenDetail =
        "The frame carries xdr:cNvPr/@hidden, so Excel does not show it and FS-03 OPEN-50 gives it "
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
    /// <para><b>Why a form control is counted off the part graph and not off the frames.</b> A
    /// control is written into the worksheet's drawing as an ordinary <c>xdr:sp</c>, and FS-03 §14
    /// gives <c>F-LAY-form-control</c> to "a form control's shape … wherever the producer wrote
    /// it" — which states no rule for telling that shape from an autoshape. Inferring one from the
    /// markup Excel happens to emit would be a guess about Excel (CONTRIBUTING.md's first rule), so what
    /// is counted instead is the thing the package states outright: the <c>ctrlProp</c>
    /// relationship FS-01 §2.4 hands to this layer by name, one part per control.
    /// <b>FS-03 OPEN-53</b> records that the per-shape attribution is unstated, and what it costs:
    /// the control's own <c>xdr:sp</c> is <em>also</em> counted, under <c>F-LAY-shape</c>, so a
    /// sheet with one button reports one shape and one form control.</para>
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
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(worksheetPart);
        ArgumentException.ThrowIfNullOrEmpty(sheetName);
        ArgumentNullException.ThrowIfNull(report);

        foreach (GraphPart part in graph.OfRole(PartRole.FormControl))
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
        FeatureStatus status = frame.Hidden ? FeatureStatus.Skipped : FeatureStatus.Unsupported;
        string detail = frame.Hidden ? HiddenDetail : Detail(frame);

        // Twenty rows would be one lookup table if the registry allowed it: analyzer RENDLIO003
        // (FS-00 §9) accepts only a literal Features.* constant at a ReportBuilder.Add call site,
        // so each arm is written out. What the repetition buys is the property FS-00 §7 wants — a
        // registry row renamed or removed breaks this file at the next build.
        switch (frame.Kind)
        {
            case DrawingFrameKind.Picture:
                report.Add(Features.F_IMG_Picture, status, where, detail);
                break;

            case DrawingFrameKind.TextBox:
                report.Add(Features.F_LAY_Textbox, status, where, detail);
                break;

            case DrawingFrameKind.Shape:
            case DrawingFrameKind.Connector:
            case DrawingFrameKind.GroupShape:
                // FS-19 §11: "a frame kind layer 7 draws is reported by the layer at the moment of
                // drawing; the pre-render emitter reports only the kinds it does not yet draw, and
                // stops reporting a kind when its rendering child lands." RE-1162 phase 4a is that
                // child for these three — `Rendlio.Layout.ShapeFramePainter` records
                // `F-LAY-shape`, `F-LAY-connector` and `F-LAY-group-shape` at the grade each
                // frame's own rules earn — so reporting them here too would double every one of
                // them. A TEXT BOX keeps its row above: §7's body is phase 5's, so `F-LAY-textbox`
                // is still a kind nothing draws. Its *outline* is drawn, and is one
                // `F-LAY-shape` occurrence written by that painter, which is §11's "a shape with
                // text is one `F-LAY-shape` AND one `F-LAY-textbox`".
                break;

            case DrawingFrameKind.GraphicFrame when frame.Graphic == GraphicFrameContent.SmartArt:
                report.Add(Features.F_LAY_Smartart, status, where, detail);
                break;

            case DrawingFrameKind.GraphicFrame:
            case DrawingFrameKind.ContentPart:
            case DrawingFrameKind.Unknown:
            default:
                // Named rather than left to an unwritten default, so the silence is on the record
                // as FS-03 §14's decision and not as one this switch forgot: a chart frame is
                // FS-05 §12's and is already reported there; a table, an OLE object, an unknown
                // @uri, an ISF/ink content part and an anchor whose content child this reader does
                // not recognise have no F-LAY-* row, and §14 names RE-1228 as the front that
                // decides them. Minting one here by implication is exactly what FS-00 §15 rule 2
                // forbids. See this type's remarks.
                break;
        }
    }

    private static string Detail(DrawingFrame frame) => frame.Kind switch
    {
        // §2.1 owes a picture with no bytes a different sentence from one whose bytes this
        // milestone does not draw, and the frame carries which it is. The status is the same
        // `unsupported` either way — the page loses a picture in all three cases — so these do not
        // split the entry; what they change is the `detail` FS-09 §6 aggregates, and the two
        // byteless arms additionally earn a W-code of their own (W4106 for the dangling one,
        // raised by the images module, which is the stage that knows which parts were admitted).
        DrawingFrameKind.Picture => frame.Source switch
        {
            PictureSource.Dangling => DanglingPictureDetail,
            PictureSource.Linked => LinkedPictureDetail,
            _ => PictureDetail,
        },
        DrawingFrameKind.Shape => ShapeDetail,
        DrawingFrameKind.TextBox => TextBoxDetail,
        DrawingFrameKind.Connector => ConnectorDetail,
        DrawingFrameKind.GroupShape => GroupShapeDetail,
        _ => SmartArtDetail,
    };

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
