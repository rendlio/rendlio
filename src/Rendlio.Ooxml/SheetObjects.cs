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

/// <summary>One <c>control</c> of a sheet whose relationship leads to a <c>ctrlProp</c> part (FS-01 §4.15).</summary>
/// <param name="ShapeId">The id of the legacy shape it is, as <see cref="SheetObject.ShapeId"/>.</param>
/// <param name="Name"><c>control/@name</c>.</param>
/// <param name="PropertiesId">The relationship id of its <c>ctrlProp</c> part.</param>
/// <param name="Anchor">Its own <c>anchor</c>, or <see langword="null"/> when it states not both corners.</param>
/// <param name="Print">
/// <c>controlPr/@print</c>, true where the element does not state it; <see langword="null"/> without the element,
/// and then Excel prints nothing of the control.
/// </param>
internal sealed record SheetControl(string ShapeId, string? Name, string PropertiesId, DrawingAnchor? Anchor, bool? Print);

/// <summary>
/// Joins what a worksheet, its drawing part and its legacy drawing each say about an embedded object, an
/// ActiveX control, a picture of the old kind (FS-01 §4.13) or a form control (§4.15) to one frame.
/// </summary>
/// <remarks>
/// <b>Why three parts.</b> The worksheet names the object and since Excel 2010 its picture and its place;
/// the legacy drawing has the shape by which it prints, with the fill, the line and the crop; and the
/// drawing part has a stand-in that says only where among the pictures and shapes it is painted.
/// </remarks>
internal static class SheetObjects
{
    /// <summary>The width of a line that states none (FS-19 §5).</summary>
    private const double DefaultLineEmu = 9525.0;
    private const double EmuPerPoint = 12700.0;

    private const string ObjectElement = "oleObject";
    private const string ControlElement = "control";

    /// <summary>Reads one <c>oleObjects</c> or <c>controls</c>, leaving the reader on its end tag.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="objects">Where the objects go, in document order.</param>
    /// <param name="forms">Where the form controls go, in document order.</param>
    /// <param name="isForm">Whether a control's <c>@r:id</c> leads to a form control.</param>
    /// <param name="governor">The run's governor: a checkpoint per object.</param>
    /// <param name="report">The run accumulator, for W2010.</param>
    /// <param name="where">Where a W2010 points.</param>
    internal static void Read(
        XmlReader reader,
        List<SheetObject> objects,
        List<SheetControl> forms,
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
            string? leads = reader.GetAttribute("id", OoxmlNamespaces.OfficeDocumentRelationships);
            Stated stated = ReadStated(reader, report, where);
            if (leads is not null && isForm(leads))
            {
                forms.Add(new SheetControl(stated.ShapeId, stated.Name, leads, stated.Anchor, stated.Print));
                return true;
            }

            // Excel passes over an objectPr that names no picture, with its place and its print.
            SheetObject one = stated.ImageId is null
                ? new SheetObject(stated.ShapeId, stated.Name, null, null, null)
                : new SheetObject(stated.ShapeId, stated.Name, stated.ImageId, stated.Anchor, stated.Print);
            if (one.ImageId is not null
                && objects.Count(static held => held.ImageId is not null) >= governor.Limits.MaxImagesPerSheet)
            {
                throw new ResourceLimitException(
                    LimitKind.ImagesPerSheet, where.Sheet ?? string.Empty, governor.Limits.MaxImagesPerSheet);
            }

            objects.Add(one);
            return true;
        });
    }

    /// <summary>The ids of the legacy shapes of everything that a sheet's <c>oleObjects</c> and <c>controls</c> list.</summary>
    /// <param name="objects">The objects.</param>
    /// <param name="forms">The form controls.</param>
    /// <returns>The ids, as a stand-in names one (<see cref="LegacyLink"/>).</returns>
    internal static IReadOnlySet<string> Listed(IEnumerable<SheetObject> objects, IEnumerable<SheetControl> forms) =>
        new HashSet<string>(
            objects.Select(static one => one.ShapeId).Concat(forms.Select(static one => one.ShapeId)), StringComparer.Ordinal);

    /// <summary>The id of the legacy shape that goes by a number in the sheet and in its drawing part.</summary>
    /// <param name="number"><c>oleObject/@shapeId</c>, <c>control/@shapeId</c> or <c>cNvPr/@id</c>.</param>
    /// <returns><c>_x0000_s1025</c> for 1025.</returns>
    internal static string ShapeName(string? number) => "_x0000_s" + number?.Trim();

    /// <summary>Puts the objects among the frames of the sheet's drawing part.</summary>
    /// <param name="anchored">The frames of the drawing part, its stand-ins among them.</param>
    /// <param name="objects">The objects the worksheet names.</param>
    /// <param name="controls">The form controls it names.</param>
    /// <param name="legacy">The legacy drawing, or <see langword="null"/> when it could not be read.</param>
    /// <param name="ofSheet">Resolves a relationship id of the worksheet.</param>
    /// <param name="ofLegacy">Resolves a relationship id of the legacy drawing.</param>
    /// <param name="ofControl">Reads the <c>ctrlProp</c> part that a relationship id of the worksheet leads to.</param>
    /// <returns>
    /// The frames, in the order they are painted: an object where its stand-in is, also inside a group, if the
    /// worksheet names its picture, a form control where its stand-in is, and any other above everything else.
    /// </returns>
    internal static IReadOnlyList<DrawingFrame> Place(
        IReadOnlyList<AnchoredFrame> anchored,
        IReadOnlyList<SheetObject> objects,
        IReadOnlyList<SheetControl> controls,
        LegacyDrawing? legacy,
        Func<string, GraphPart?> ofSheet,
        Func<string, GraphPart?> ofLegacy,
        Func<string, StatedControl?> ofControl) =>
        new Joining(objects, controls, legacy, ofSheet, ofLegacy, ofControl).Frames(anchored);

    /// <summary>One sheet's join: which of its objects and legacy shapes have found their place.</summary>
    private sealed class Joining
    {
        private readonly IReadOnlyList<SheetObject> _objects;
        private readonly Func<string, GraphPart?> _ofSheet;
        private readonly Func<string, GraphPart?> _ofLegacy;
        private readonly Func<string, StatedControl?> _ofControl;
        private readonly bool _legacyRead;

        // The form controls: the first of each id, as the worksheet lists it and as the legacy drawing draws it, and
        // the ids of those that are among the frames already.
        private readonly IReadOnlyList<LegacyForm> _forms;
        private readonly Dictionary<string, LegacyForm> _drawn = new(StringComparer.Ordinal);
        private readonly Dictionary<string, SheetControl> _controls = new(StringComparer.Ordinal);
        private readonly HashSet<string> _placed = new(StringComparer.Ordinal);
        private readonly Dictionary<string, SheetObject> _stated = new(StringComparer.Ordinal);

        // The shapes stand in a list and not by their ids: Excel paints both of two with one id, and the first
        // of them is the one that an object or a stand-in means.
        private readonly IReadOnlyList<LegacyShape> _shapes;
        private readonly bool[] _taken;
        private readonly Dictionary<string, int> _first = new(StringComparer.Ordinal);

        internal Joining(
            IReadOnlyList<SheetObject> objects,
            IReadOnlyList<SheetControl> controls,
            LegacyDrawing? legacy,
            Func<string, GraphPart?> ofSheet,
            Func<string, GraphPart?> ofLegacy,
            Func<string, StatedControl?> ofControl)
        {
            _objects = objects;
            _ofSheet = ofSheet;
            _ofLegacy = ofLegacy;
            _ofControl = ofControl;
            _legacyRead = legacy is not null;
            _forms = legacy?.Forms ?? [];
            foreach (LegacyForm form in _forms)
            {
                _drawn.TryAdd(form.Id, form);
            }

            foreach (SheetControl control in controls)
            {
                _controls.TryAdd(control.ShapeId, control);
            }

            _shapes = legacy?.Pictures ?? [];
            _taken = new bool[_shapes.Count];
            for (int at = 0; at < _shapes.Count; at++)
            {
                _first.TryAdd(_shapes[at].Id, at);
            }

            foreach (SheetObject one in objects)
            {
                _stated.TryAdd(one.ShapeId, one);
            }
        }

        internal List<DrawingFrame> Frames(IReadOnlyList<AnchoredFrame> anchored)
        {
            var frames = new List<DrawingFrame>(anchored.Count);
            foreach (AnchoredFrame one in anchored)
            {
                DrawingFrame frame = one.Frame;
                if (one.StandsFor is { } id
                    && StandsForAnother(id, frame.Name, frame.Hidden, frame.Content, frame.Anchor, out DrawingFrame? held))
                {
                    if (held is not null)
                    {
                        frames.Add(held);
                    }

                    continue;
                }

                if (one.Twin is { } twin)
                {
                    Take(twin);
                    frame = frame with { Constructs = Camera(frame.Constructs) };
                }

                frames.Add(one.Members.Count > 0 && frame.Content is GroupContent group
                    ? frame with { Content = Group(group, one) }
                    : frame);
            }

            for (int at = 0; at < _shapes.Count; at++)
            {
                if (!_taken[at])
                {
                    _stated.Remove(_shapes[at].Id, out SheetObject? one);
                    frames.Add(Shaped(_shapes[at], one, standIn: null));
                }
            }

            foreach (string id in _forms.Select(static form => form.Id).Concat(_controls.Keys))
            {
                if (_placed.Add(id))
                {
                    frames.Add(Control(id, standIn: null, words: null, Nowhere));
                }
            }

            foreach (SheetObject one in _objects)
            {
                if (_stated.Remove(one.ShapeId))
                {
                    // An object without a shape is printed by the picture and the place that the worksheet names.
                    // One without those prints nothing, and of one whose legacy drawing cannot be read nobody can
                    // say what it looks like.
                    frames.Add(_legacyRead && one.ImageId is { } image
                        ? Shapeless(one, image, standIn: null, hidden: false, content: null, Nowhere)
                        : Unshown(one, hidden: _legacyRead));
                }
            }

            return frames;
        }

        /// <summary>A group whose members that stand for an object are that object, at every depth.</summary>
        private GroupContent Group(GroupContent group, AnchoredFrame root)
        {
            var members = new List<GroupMember>(group.Members.Count);
            foreach (GroupMember member in group.Members)
            {
                LegacyLink? link = root.Members.GetValueOrDefault(member);
                if (link?.StandsFor is { } id
                    && StandsForAnother(id, member.Name, member.Hidden, member.Content, root.Frame.Anchor, out DrawingFrame? held))
                {
                    if (held is not null)
                    {
                        members.Add(Member(member, held));
                    }

                    continue;
                }

                if (link?.Twin is { } twin)
                {
                    Take(twin);
                }

                members.Add(member.Content switch
                {
                    PictureContent picture when link?.Twin is not null =>
                        member with { Content = picture with { Constructs = Camera(picture.Constructs) } },
                    GroupContent nested => member with { Content = Group(nested, root) },
                    _ => member,
                });
            }

            return group with { Members = members };
        }

        /// <summary>What a stand-in comes to.</summary>
        /// <param name="id">The id of the legacy shape it stands for.</param>
        /// <param name="name">Its name.</param>
        /// <param name="hidden">Whether it is hidden, as Excel writes it.</param>
        /// <param name="content">Its own fill and line.</param>
        /// <param name="anchor">Where it, or its group, stands.</param>
        /// <param name="held">The object to paint in its place, or <see langword="null"/> for nothing.</param>
        /// <returns><see langword="false"/> when it is a shape like any other.</returns>
        private bool StandsForAnother(
            string id,
            string? name,
            bool hidden,
            DrawingContent? content,
            DrawingAnchor anchor,
            out DrawingFrame? held)
        {
            held = null;

            // Only an object whose picture the worksheet names does Excel paint where its stand-in is.
            if (_legacyRead && _stated.TryGetValue(id, out SheetObject? one) && one.ImageId is { } image)
            {
                _stated.Remove(id);
                held = Take(id) is { } shape
                    ? Shaped(shape, one, name)
                    : Shapeless(one, image, name, hidden, content as ShapeContent, anchor);
                return true;
            }

            // A stand-in that is not hidden is a shape of its own in Excel, and where the object has neither a
            // picture nor a legacy shape it is all that Excel prints of it.
            if (!hidden && _legacyRead && !IsLeft(id))
            {
                _stated.Remove(id);
            }

            if (_drawn.ContainsKey(id) || _controls.ContainsKey(id))
            {
                if (_placed.Add(id))
                {
                    held = Control(id, name, (content as ShapeContent)?.Text, anchor);
                }

                return true;
            }

            // Any other object is reported at the end.
            return hidden && (IsLeft(id) || _stated.ContainsKey(id));
        }

        /// <summary>
        /// A form control (§4.15). Its shape in the legacy drawing has to be there, whatever else says that it is; the
        /// worksheet says where it stands and whether it prints, and its own part what it shows. How many rows a list has
        /// only that shape says.
        /// </summary>
        /// <param name="id">The id of its shape.</param>
        /// <param name="standIn">The name of its stand-in, or <see langword="null"/> without one.</param>
        /// <param name="words">The words of its stand-in.</param>
        /// <param name="anchor">Where the stand-in, or its group, stands.</param>
        private DrawingFrame Control(string id, string? standIn, TextBody? words, DrawingAnchor anchor)
        {
            SheetControl? stated = _controls.GetValueOrDefault(id);
            LegacyForm? form = _drawn.GetValueOrDefault(id);
            FormControl? control = stated is not null && _ofControl(stated.PropertiesId) is { } part ? part.Control : form?.Control;
            (LegacyBox? box, IReadOnlyList<string> constructs) = BoxOf(control?.Kind, form);
            return new DrawingFrame(
                DrawingFrameKind.FormControl,
                GraphicFrameContent.None,
                stated?.Anchor ?? (ReferenceEquals(anchor, Nowhere) ? form?.Anchor ?? Nowhere : anchor),
                standIn ?? stated?.Name ?? id,

                // Without a shape, or with a control element that says nothing more, Excel prints nothing. Of a
                // legacy drawing that cannot be read nobody can say.
                _legacyRead && (form is null or { Hidden: true } || stated is { Print: null }),
                ChartPartName: null,
                ImagePartName: null,
                PictureSource.None,
                Content: null,
                stated?.Print ?? form?.PrintObject ?? true,
                Constructs: box is null ? null : Named(constructs))
            {
                Box = box,
                Control = _legacyRead && control is not null
                    ? control with { Text = words ?? form?.Control?.Text, Rows = form?.Control?.Rows ?? 0 }
                    : null,
            };
        }

        /// <summary>
        /// What Excel prints of the fill and the line that the legacy drawing gives a control: both of a check box and an
        /// option button, the fill of a label, through which nothing is seen, and nothing of the others, whatever is
        /// stated there.
        /// </summary>
        private static (LegacyBox? Box, IReadOnlyList<string> Constructs) BoxOf(FormControlKind? kind, LegacyForm? form) =>
            (kind, form?.Box) switch
            {
                (FormControlKind.CheckBox or FormControlKind.OptionButton, { } box) => (box, form!.Constructs),
                (FormControlKind.Label, { Fill: { } fill } box) => (
                    box with { Fill = fill.ToOpaque(), Line = null },
                    [.. form!.Constructs.Where(static name => !name.Contains("stroke", StringComparison.Ordinal))]),
                _ => (null, []),
            };

        private bool IsLeft(string id) => _first.TryGetValue(id, out int at) && !_taken[at];

        /// <summary>
        /// The first shape of an id, which is then spoken for: by its stand-in, or by the picture of the drawing
        /// part that is printed in its place.
        /// </summary>
        private LegacyShape? Take(string id)
        {
            if (!IsLeft(id))
            {
                return null;
            }

            int at = _first[id];
            _taken[at] = true;
            return _shapes[at];
        }

        /// <summary>An object that a legacy shape shows, or a picture that has no object.</summary>
        private DrawingFrame Shaped(LegacyShape shape, SheetObject? one, string? standIn)
        {
            (string? image, PictureSource source) = one?.ImageId is { } own
                ? Image(_ofSheet(own))
                : shape.ImageId is { } id ? Image(_ofLegacy(id)) : (null, PictureSource.None);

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
                Constructs: Named(shape.Constructs))
            {
                Box = shape.Box,
            };
        }

        /// <summary>
        /// An object that no legacy shape shows, as Apache POI writes it: the picture and the place are the
        /// worksheet's, and the fill and the line are those of the stand-in.
        /// </summary>
        private DrawingFrame Shapeless(
            SheetObject one,
            string imageId,
            string? standIn,
            bool hidden,
            ShapeContent? content,
            DrawingAnchor anchor)
        {
            (string? image, PictureSource source) = Image(_ofSheet(imageId));
            var undrawn = new List<string>();
            LegacyBox? box = content is null ? null : Box(content, image, undrawn);
            return new DrawingFrame(
                DrawingFrameKind.EmbeddedObject,
                GraphicFrameContent.None,
                one.Anchor ?? anchor,
                standIn ?? one.Name ?? one.ShapeId,
                hidden,
                ChartPartName: null,
                image,
                source,
                Content: null,
                one.Print ?? true,
                Constructs: Named(undrawn))
            {
                Box = box,
            };
        }
    }

    /// <summary>The fill and the line of a stand-in, whose outline, angle and text Excel does not print.</summary>
    /// <param name="content">The stand-in.</param>
    /// <param name="image">The part of the object's picture, which lies over the fill.</param>
    /// <param name="undrawn">Where the names of what it states beyond them go.</param>
    /// <returns>The box, or <see langword="null"/> when it has neither.</returns>
    private static LegacyBox? Box(ShapeContent content, string? image, List<string> undrawn)
    {
        Rgba? fill = Colour(content.Fill);
        Rgba? line = Colour(content.Line?.Fill);
        if (line is not null && content.Line?.Dash is not (null or LineDash.Preset { Value: "solid" }))
        {
            undrawn.Add("a:prstDash");
        }

        if (line is not null && content.Line?.Compound is not (null or LineCompound.SingleLine))
        {
            undrawn.Add("a:ln/@cmpd");
        }

        if (content.Effects != ShapeEffects.None)
        {
            undrawn.Add("a:effectLst");
        }

        return fill is null && line is null
            ? null
            : new LegacyBox(fill, line, (content.Line?.Width ?? DefaultLineEmu) / EmuPerPoint);

        Rgba? Colour(ShapeFill? paint)
        {
            switch (paint)
            {
                case ShapeFill.Solid solid:
                    return solid.Color?.Color;

                case ShapeFill.Gradient:
                    undrawn.Add("a:gradFill");
                    return null;

                case ShapeFill.Pattern:
                    undrawn.Add("a:pattFill");
                    return null;

                // The picture of the object once more, under itself.
                case ShapeFill.Blip blip when blip.ImagePartName == image:
                    return null;

                case ShapeFill.Blip:
                    undrawn.Add("a:blipFill");
                    return null;

                default:
                    return null;
            }
        }
    }

    /// <summary>A member of a group with the object it stands for, in the place that the group gives it.</summary>
    private static GroupMember Member(GroupMember standIn, DrawingFrame held)
    {
        ShapeTransform? place = (standIn.Content as ShapeContent)?.Transform;
        return new GroupMember(
            held.Kind,
            held.Graphic,
            held.Name,
            held.Hidden,
            Content: null,
            ChartPartName: null,
            held.ImagePartName,
            held.Source)
        {
            Embedded = held with { Transform = new PictureTransform(0, false, false, place?.Extent, place?.Offset) },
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

    private static PictureConstructs? Named(IReadOnlyList<string> constructs) =>
        constructs.Count == 0 ? null : new PictureConstructs(constructs);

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

    /// <summary>What an <c>oleObject</c> or a <c>control</c> says, before it is known which of the two kinds it is.</summary>
    private readonly record struct Stated(string ShapeId, string? Name, string? ImageId, DrawingAnchor? Anchor, bool? Print);

    private static Stated ReadStated(XmlReader reader, ReportBuilder report, ReportLocation where)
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

        return new Stated(shape, name, image, anchor, print);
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
