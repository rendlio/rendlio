using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// The anchored frames of a sheet as FS-03 §5.5 has them print: none on a sheet in draft, and in black, white and grey
/// on one in black and white.
/// </summary>
/// <remarks>
/// <b>The frames are changed and not what is drawn of them</b>, so a painter draws a red shape of such a sheet as the
/// white one that Excel prints, and grades it as one: a gradient that prints white is no approximation. The sheet's own
/// frames stay as the file has them; what a page holds and how many there are is decided from those (§4.2).
/// </remarks>
internal static class PrintedDrawings
{
    /// <summary>The frames of a sheet, in document order.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <returns>As many frames as the sheet has, each as it prints.</returns>
    internal static IEnumerable<DrawingFrame> Of(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        return !sheet.PrintsDrawings
            ? sheet.Drawings.Select(static frame => frame with { PrintsWithSheet = false })
            : sheet.InBlackAndWhite
                ? sheet.Drawings.Select(InBlackAndWhite)
                : sheet.Drawings;
    }

    /// <summary>One frame of a sheet in black and white.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>
    /// The frame: its shapes white, their lines and texts black, its pictures and charts marked as grey. Only a form
    /// control keeps what is behind it, as a grey (measured).
    /// </returns>
    internal static DrawingFrame InBlackAndWhite(DrawingFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        return frame with
        {
            InBlackAndWhite = true,
            Content = InBlackAndWhite(frame.Content),
            Constructs = InBlackAndWhite(frame.Constructs),
            Box = InBlackAndWhite(frame.Box, isGrey: frame.Kind == DrawingFrameKind.FormControl),
            Control = frame.Control is { } control ? control with { Text = Black(control.Text) } : null,
        };
    }

    private static DrawingContent? InBlackAndWhite(DrawingContent? content) => content switch
    {
        ShapeContent shape => shape with
        {
            Fill = Filled(shape.Fill, Rgba.White),
            Line = Black(shape.Line),
            Effects = InBlackAndWhite(shape.Effects),
            StyleReferences = Black(shape.StyleReferences),
            Text = Black(shape.Text),
        },
        ConnectorContent connector => connector with
        {
            Fill = Filled(connector.Fill, Rgba.White),
            Line = Black(connector.Line),
            Effects = InBlackAndWhite(connector.Effects),
        },
        GroupContent group => group with
        {
            Fill = Filled(group.Fill, Rgba.White),
            Members = InBlackAndWhite(group.Members),
        },
        DiagramContent diagram => diagram with
        {
            Fill = Filled(diagram.Fill, Rgba.White),
            Line = Black(diagram.Line),
            Effects = InBlackAndWhite(diagram.Effects),
            Members = [.. diagram.Members.Zip(InBlackAndWhite(diagram.Members), WithItsPicture)],
        },
        PictureContent picture => picture with { Constructs = InBlackAndWhite(picture.Constructs) },
        _ => content,
    };

    /// <summary>
    /// The picture that fills a shape of a diagram stays, and is drawn grey, as Excel prints it where the diagram's layout
    /// keeps the shape for a picture. One in any other shape it leaves white (measured). The finished drawing does not
    /// tell the two apart, which the report says.
    /// </summary>
    private static GroupMember WithItsPicture(GroupMember member, GroupMember printed) =>
        member.Content is ShapeContent { Fill: ShapeFill.Blip picture } && printed.Content is ShapeContent shape
            ? printed with { Content = shape with { Fill = picture } }
            : printed;

    private static GroupMember[] InBlackAndWhite(IReadOnlyList<GroupMember> members) =>
    [
        .. members.Select(static member => member with
        {
            Content = InBlackAndWhite(member.Content),
            Embedded = member.Embedded is { } held ? InBlackAndWhite(held) : null,
        }),
    ];

    /// <summary>What a picture stands on is the grey of its colour, and not white as in a shape; its line is black (measured).</summary>
    private static PictureConstructs? InBlackAndWhite(PictureConstructs? constructs) => constructs?.Look is not { } look
        ? constructs
        : constructs with
        {
            Look = look with { Fill = Grey(look.Fill), Line = Black(look.Line), Effects = InBlackAndWhite(look.Effects) },
        };

    /// <summary>A shadow is black and a glow white, and so seen only where it covers something (measured).</summary>
    private static ShapeEffects InBlackAndWhite(ShapeEffects effects) => effects with
    {
        Shadow = effects.Shadow is { } shadow ? shadow with { Color = Black(shadow.Color) } : null,
        InnerShadow = effects.InnerShadow is { } inner ? inner with { Color = Black(inner.Color) } : null,
        Glow = effects.Glow is { } glow ? glow with { Color = glow.Color is { } color ? Tinted(color, Rgba.White) : null } : null,
    };

    private static LegacyBox? InBlackAndWhite(LegacyBox? box, bool isGrey) => box is null
        ? null
        : box with
        {
            Fill = box.Fill is { } fill ? isGrey ? fill.ToGrey() : Tinted(Rgba.White, fill.A) : null,
            Line = box.Line is { } line ? Tinted(Rgba.Black, line.A) : null,
        };

    /// <summary>
    /// A fill in one colour: whatever paints is white, or black for a line, and as opaque as it was. What is no fill, and
    /// what is left to the group, stays so.
    /// </summary>
    /// <remarks>
    /// The stops of a gradient and the two colours of a pattern keep their own opacity (measured), so one whose colours
    /// are not equally opaque stays what it is, in the one colour.
    /// </remarks>
    private static ShapeFill? Filled(ShapeFill? fill, Rgba paint) => fill switch
    {
        null or ShapeFill.NoFill or ShapeFill.Group => fill,

        // Nothing says which colour this is, and the painter draws none and reports it.
        ShapeFill.Solid { Color: null or { IsPlaceholder: true } } => fill,
        ShapeFill.Solid { Color: { } color } => new ShapeFill.Solid(Tinted(color, paint)),
        ShapeFill.Gradient { Stops: [{ Color: { } first }, ..] stops } gradient => stops.All(stop => stop.Color?.Color.A == first.Color.A)
            ? new ShapeFill.Solid(Tinted(first, paint))
            : gradient with { Stops = [.. stops.Select(stop => stop with { Color = stop.Color is { } color ? Tinted(color, paint) : null })] },
        ShapeFill.Pattern { Foreground: { } front, Background: { } back } pattern => front.Color.A == back.Color.A
            ? new ShapeFill.Solid(Tinted(front, paint))
            : pattern with { Foreground = Tinted(front, paint), Background = Tinted(back, paint) },
        _ => new ShapeFill.Solid(ShapeColor.Of(paint)),
    };

    /// <summary>A fill in the greys of its colours.</summary>
    private static ShapeFill? Grey(ShapeFill? fill) => fill switch
    {
        ShapeFill.Solid solid => solid with { Color = Grey(solid.Color) },
        ShapeFill.Gradient gradient => gradient with { Stops = [.. gradient.Stops.Select(static stop => stop with { Color = Grey(stop.Color) })] },
        ShapeFill.Pattern pattern => pattern with { Foreground = Grey(pattern.Foreground), Background = Grey(pattern.Background) },
        _ => fill,
    };

    private static ShapeColor? Grey(ShapeColor? color) =>
        color is null or { IsPlaceholder: true } ? color : ShapeColor.Of(color.Color.ToGrey());

    private static ShapeColor Tinted(ShapeColor color, Rgba paint) => ShapeColor.Of(Tinted(paint, color.Color.A));

    private static ShapeLine? Black(ShapeLine? line) =>
        line is null ? null : line with { Fill = Filled(line.Fill, Rgba.Black) };

    private static StyleMatrixReferences? Black(StyleMatrixReferences? style) => style?.Font is not { } font
        ? style
        : style with { Font = font with { Color = Black(font.Color) } };

    private static ShapeColor? Black(ShapeColor? color) => color is null ? null : Tinted(color, Rgba.Black);

    private static TextBody? Black(TextBody? body) => body is null
        ? null
        : body with
        {
            Paragraphs =
            [
                .. body.Paragraphs.Select(static paragraph => paragraph with
                {
                    Runs = [.. paragraph.Runs.Select(Black)],
                    EndProperties = Black(paragraph.EndProperties),
                }),
            ],
        };

    private static TextRun Black(TextRun run) => run switch
    {
        TextRun.Text text => text with { Properties = Black(text.Properties) },
        TextRun.Field field => field with { Properties = Black(field.Properties) },
        _ => run,
    };

    private static TextRunProperties? Black(TextRunProperties? properties)
    {
        if (properties is null)
        {
            return null;
        }

        // A text filled with a gradient or a pattern is as black as any other, and as opaque as that was: where its colours are
        // not equally opaque it stays one, as a shape's fill does. Only a text without a fill stays without.
        ShapeFill? fill = Filled(properties.Fill, Rgba.Black);
        ShapeColor? plain = (fill as ShapeFill.Solid)?.Color;
        bool keeps = ShapeTextRules.DrawsNoInk(properties) || (fill is not null && plain is null);
        return properties with
        {
            Color = plain ?? Black(properties.Color),
            NonSolidFill = keeps ? properties.NonSolidFill : null,
            Fill = plain is null ? fill : null,
            Outline = Black(properties.Outline),
            Effects = properties.Effects is { } effects ? InBlackAndWhite(effects) : null,
        };
    }

    private static Rgba Tinted(Rgba paint, byte alpha) => new((paint.Value & 0xFFFF_FF00u) | alpha);
}
