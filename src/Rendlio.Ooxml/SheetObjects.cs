using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>One <c>oleObject</c> or <c>control</c> of a sheet (FS-01 §4.13).</summary>
/// <param name="ShapeId">The id of the legacy shape that shows it, <c>_x0000_s1025</c> for <c>@shapeId</c> 1025.</param>
/// <param name="Name"><c>control/@name</c>; an <c>oleObject</c> has none.</param>
/// <param name="ImageId">
/// <c>objectPr/@r:id</c> or <c>controlPr/@r:id</c>. <see langword="null"/> without one, and then nothing else
/// that the element states counts either.
/// </param>
/// <param name="Anchor">Its own <c>anchor</c>, or <see langword="null"/> when it states not both corners.</param>
/// <param name="Print">
/// <c>objectPr/@print</c>, true where the element does not state it; <see langword="null"/> without the
/// element, and then the shape's <c>x:PrintObject</c> counts.
/// </param>
internal sealed record SheetObject(string ShapeId, string? Name, string? ImageId, DrawingAnchor? Anchor, bool? Print);

/// <summary>
/// Joins what a worksheet, its drawing part and its legacy drawing each say about an embedded object, an
/// ActiveX control or a picture of the old kind to one frame (FS-01 §4.13).
/// </summary>
/// <remarks>
/// <b>Why three parts.</b> The worksheet names the object and since Excel 2010 its picture and its place;
/// the legacy drawing has the shape by which it prints, with the fill, the line and the crop; and the
/// drawing part has a stand-in that says only where among the pictures and shapes it is painted.
/// </remarks>
internal static class SheetObjects
{
    private const string ObjectElement = "oleObject";
    private const string ControlElement = "control";

    /// <summary>Reads one <c>oleObjects</c> or <c>controls</c>, leaving the reader on its end tag.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="objects">Where the objects go, in document order.</param>
    /// <param name="forms">Where the ids of the form controls' shapes go; nothing else of one is read here.</param>
    /// <param name="isForm">Whether a control's <c>@r:id</c> leads to a form control.</param>
    /// <param name="governor">The run's governor: a checkpoint per object.</param>
    /// <param name="report">The run accumulator, for W2010.</param>
    /// <param name="where">Where a W2010 points.</param>
    internal static void Read(
        XmlReader reader,
        List<SheetObject> objects,
        List<string> forms,
        Func<string?, bool> isForm,
        ResourceGovernor governor,
        ReportBuilder report,
        ReportLocation where)
    {
        var checkpoints = CheckpointCounter.PerEntry(governor, PipelineStage.Parse);
        XmlSubtree.Children(reader, () =>
        {
            if (!IsMain(reader, ObjectElement) && !IsMain(reader, ControlElement))
            {
                return false;
            }

            checkpoints.Advance();
            if (isForm(reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships)))
            {
                forms.Add(ShapeName(reader.GetAttribute("shapeId")));
                return false;
            }

            objects.Add(ReadObject(reader, report, where));
            return true;
        });
    }

    /// <summary>The ids of the legacy shapes of everything that a sheet's <c>oleObjects</c> and <c>controls</c> list.</summary>
    /// <param name="objects">The objects.</param>
    /// <param name="forms">The form controls.</param>
    /// <returns>The ids, as a stand-in names one (<see cref="LegacyLink"/>).</returns>
    internal static IReadOnlySet<string> Listed(IEnumerable<SheetObject> objects, IEnumerable<string> forms) =>
        new HashSet<string>(objects.Select(static one => one.ShapeId).Concat(forms), StringComparer.Ordinal);

    /// <summary>The id of the legacy shape that goes by a number in the sheet and in its drawing part.</summary>
    /// <param name="number"><c>oleObject/@shapeId</c>, <c>control/@shapeId</c> or <c>cNvPr/@id</c>.</param>
    /// <returns><c>_x0000_s1025</c> for 1025.</returns>
    internal static string ShapeName(string? number) => "_x0000_s" + number?.Trim();

    /// <summary>Puts the objects among the frames of the sheet's drawing part.</summary>
    /// <param name="anchored">The frames of the drawing part, its stand-ins among them.</param>
    /// <param name="objects">The objects the worksheet names.</param>
    /// <param name="sheetForms">The ids of the shapes of the form controls it names.</param>
    /// <param name="legacy">The legacy drawing, or <see langword="null"/> when it could not be read.</param>
    /// <param name="ofSheet">Resolves a relationship id of the worksheet.</param>
    /// <param name="ofLegacy">Resolves a relationship id of the legacy drawing.</param>
    /// <returns>
    /// The frames, in the order they are painted: an object where its stand-in is, if the worksheet names its
    /// picture, and any other above everything else.
    /// </returns>
    internal static IReadOnlyList<DrawingFrame> Place(
        IReadOnlyList<AnchoredFrame> anchored,
        IReadOnlyList<SheetObject> objects,
        IReadOnlyList<string> sheetForms,
        LegacyDrawing? legacy,
        Func<string, GraphPart?> ofSheet,
        Func<string, GraphPart?> ofLegacy)
    {
        var frames = new List<DrawingFrame>(anchored.Count);
        var shapes = new Dictionary<string, LegacyShape>(StringComparer.Ordinal);
        foreach (LegacyShape shape in legacy?.Pictures ?? [])
        {
            shapes.TryAdd(shape.Id, shape);
        }

        var stated = new Dictionary<string, SheetObject>(StringComparer.Ordinal);
        foreach (SheetObject one in objects)
        {
            stated.TryAdd(one.ShapeId, one);
        }

        HashSet<string> forms = new(
            (legacy?.Forms ?? []).Select(static form => form.Id).Concat(sheetForms), StringComparer.Ordinal);

        // A shape taken out of `shapes` is spoken for: by its stand-in, or by the picture of the drawing part
        // that is printed in its place.
        foreach (AnchoredFrame one in anchored)
        {
            if (one.StandsFor is { } id)
            {
                // Only for an object whose picture the worksheet names does Excel paint it where its stand-in is.
                if (stated.TryGetValue(id, out SheetObject? held) && held.ImageId is not null
                    && shapes.Remove(id, out LegacyShape? shape))
                {
                    frames.Add(Frame(shape, held, one.Frame.Name, ofSheet, ofLegacy));
                    stated.Remove(id);
                    continue;
                }

                // A form control is reported where its shape is read, and any other object below. A stand-in
                // that is not hidden is a shape of its own in Excel.
                if (forms.Contains(id) || (one.Frame.Hidden && (shapes.ContainsKey(id) || stated.ContainsKey(id))))
                {
                    continue;
                }
            }

            if (one.Twin is { } twin)
            {
                // A picture that shows cells. Excel paints the cells anew, and what the file holds is the
                // picture of the last time.
                shapes.Remove(twin);
                frames.Add(one.Frame with { Constructs = Camera(one.Frame.Constructs) });
                continue;
            }

            frames.Add(one.Frame);
        }

        foreach (LegacyShape shape in legacy?.Pictures ?? [])
        {
            if (shapes.Remove(shape.Id))
            {
                frames.Add(Frame(shape, stated.GetValueOrDefault(shape.Id), standIn: null, ofSheet, ofLegacy));
                stated.Remove(shape.Id);
            }
        }

        // What is left has no shape that shows it. Excel prints nothing of such an object, and of one whose
        // legacy drawing cannot be read nobody can say where it stands.
        foreach (SheetObject one in objects)
        {
            if (stated.Remove(one.ShapeId))
            {
                frames.Add(Unshown(one, hidden: legacy is not null));
            }
        }

        return frames;
    }

    private static DrawingFrame Frame(
        LegacyShape shape,
        SheetObject? one,
        string? standIn,
        Func<string, GraphPart?> ofSheet,
        Func<string, GraphPart?> ofLegacy)
    {
        (string? image, PictureSource source) = one?.ImageId is { } own
            ? Image(ofSheet(own))
            : shape.ImageId is { } id ? Image(ofLegacy(id)) : (null, PictureSource.None);

        return new DrawingFrame(
            DrawingFrameKind.EmbeddedObject,
            GraphicFrameContent.None,
            shape.Grouped ? Nowhere : one?.Anchor ?? shape.Anchor ?? Nowhere,
            standIn ?? one?.Name ?? shape.Id,
            shape.Hidden || !shape.Drawn,
            ChartPartName: null,
            image,
            source,
            Content: null,
            one?.Print ?? shape.PrintObject,
            Crop: shape.Crop,
            Constructs: shape.Constructs.Count == 0 ? null : new PictureConstructs(shape.Constructs))
        {
            Box = shape.Box,
        };
    }

    private static DrawingFrame Unshown(SheetObject one, bool hidden) => new(
        DrawingFrameKind.EmbeddedObject,
        GraphicFrameContent.None,
        Nowhere,
        one.Name ?? one.ShapeId,
        hidden,
        ChartPartName: null,
        ImagePartName: null,
        PictureSource.None,
        Content: null,
        one.Print ?? true);

    private static PictureConstructs Camera(PictureConstructs? others) =>
        new([.. others?.Elements ?? [], "a14:cameraTool"], others?.Recolour);

    private static (string? Part, PictureSource Source) Image(GraphPart? part) => part switch
    {
        { Part: { } held } => (held.Name, PictureSource.Embedded),
        { External: true } => (null, PictureSource.Linked),
        _ => (null, PictureSource.Dangling),
    };

    private static DrawingAnchor Nowhere { get; } =
        new(DrawingAnchorKind.TwoCell, From: null, To: null, Position: null, Extent: null);

    private static SheetObject ReadObject(XmlReader reader, ReportBuilder report, ReportLocation where)
    {
        string? name = IsMain(reader, ControlElement) ? reader.GetAttribute("name") : null;
        string shape = ShapeName(reader.GetAttribute("shapeId"));
        string? image = null;
        DrawingAnchor? anchor = null;
        bool? print = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsMain(reader, "objectPr") && !IsMain(reader, "controlPr"))
            {
                return false;
            }

            image = reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships);
            print = XmlAttributes.ReadBoolean(
                reader.GetAttribute("print"),
                string.Create(CultureInfo.InvariantCulture, $"{reader.LocalName}/@print"),
                report,
                where,
                fallback: true);
            XmlSubtree.Children(reader, () =>
            {
                if (!IsMain(reader, "anchor"))
                {
                    return false;
                }

                anchor = ReadAnchor(reader, report, where);
                return true;
            });
            return true;
        });

        // Excel passes over an objectPr that names no picture, with its place and its print.
        return image is null
            ? new SheetObject(shape, name, null, null, null)
            : new SheetObject(shape, name, image, anchor, print);
    }

    private static DrawingAnchor? ReadAnchor(XmlReader reader, ReportBuilder report, ReportLocation where)
    {
        DrawingAnchorCell? from = null;
        DrawingAnchorCell? to = null;
        XmlSubtree.Children(reader, () =>
        {
            switch (reader.LocalName)
            {
                case "from":
                    from = DrawingReader.ReadDrawingAnchorCell(reader, "from", report, where);
                    return true;

                case "to":
                    to = DrawingReader.ReadDrawingAnchorCell(reader, "to", report, where);
                    return true;

                default:
                    return false;
            }
        });

        return from is null || to is null
            ? null
            : new DrawingAnchor(DrawingAnchorKind.TwoCell, from, to, Position: null, Extent: null);
    }

    private static bool IsMain(XmlReader reader, string name) =>
        string.Equals(reader.LocalName, name, StringComparison.Ordinal)
        && string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);
}
