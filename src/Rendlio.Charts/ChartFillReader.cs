using System.Xml;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Charts;

/// <summary>
/// The three fills of a chart that are more than one colour: <c>a:gradFill</c>, <c>a:pattFill</c> and
/// <c>a:blipFill</c> (FS-05 §7.1).
/// </summary>
/// <remarks>
/// Each is read whole and beside its one colour: the first stop, or the foreground. That colour is what an element
/// is drawn in that cannot take the fill itself, and what a line takes, which is drawn in one colour.
/// </remarks>
internal static class ChartFillReader
{
    /// <summary>EMU in a point (FS-00 §6).</summary>
    private const double EmuPerPoint = 12700.0;

    /// <summary>Reads one <c>a:gradFill</c>, leaving the reader on its end tag.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <returns>The fill.</returns>
    internal static FillStyle Gradient(XmlReader reader, ResolvedTheme? theme)
    {
        List<GradientStop> stops = [];
        GradientShading? shading = null;
        GradientRectangle? tile = null;
        DrawingMlColor? first = null;
        bool unapplied = false;
        bool substituted = false;
        bool unread = false;

        ChartXml.Children(reader, () =>
        {
            switch (Name(reader))
            {
                case "gsLst":
                    ChartXml.Children(reader, () =>
                    {
                        if (Name(reader) is not "gs")
                        {
                            return false;
                        }

                        int position = DrawingMlPercentage.Read(reader.GetAttribute("pos")) ?? 0;
                        DrawingMlColor color = DrawingMlColors.ReadFirst(reader, theme);
                        first ??= color;
                        unapplied |= color.UnappliedTransforms;
                        substituted |= color.SubstitutedSystemColor;
                        if (color.Color is { } stated && position is >= 0 and <= DrawingMlColorTransforms.PercentageScale)
                        {
                            stops.Add(new GradientStop(position / (double)DrawingMlColorTransforms.PercentageScale, stated));
                        }
                        else
                        {
                            unread = true;
                        }

                        return true;
                    });

                    return true;

                case "lin":
                    shading = new GradientShading.Linear(
                        ChartXml.Integer(reader.GetAttribute("ang")) ?? 0,
                        reader.GetAttribute("scaled") is "1" or "true");
                    return false;

                case "path":
                    string? kind = reader.GetAttribute("path");
                    GradientRectangle? focus = null;
                    ChartXml.Children(reader, () =>
                    {
                        focus ??= Name(reader) is "fillToRect" ? Rectangle(reader) : null;
                        return false;
                    });

                    shading = new GradientShading.Path(kind, focus);
                    return true;

                case "tileRect":
                    tile = Rectangle(reader);
                    return false;

                default:
                    return false;
            }
        });

        return new FillStyle(FillKind.Gradient, null, first?.Color, unapplied, substituted)
        {
            Gradient = new ChartGradient(stops, shading, Stated(tile)) { Unread = unread },
        };
    }

    /// <summary>Reads one <c>a:pattFill</c>, leaving the reader on its end tag.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <returns>The fill.</returns>
    /// <remarks>
    /// The two colours by their names and not by their place: <c>a:bgClr</c> has the same shape, and a file may
    /// write them in any order.
    /// </remarks>
    internal static FillStyle Hatch(XmlReader reader, ResolvedTheme? theme)
    {
        string? preset = reader.GetAttribute("prst");
        DrawingMlColor? front = null;
        DrawingMlColor? back = null;

        ChartXml.Children(reader, () =>
        {
            switch (Name(reader))
            {
                case "fgClr":
                    front ??= DrawingMlColors.ReadFirst(reader, theme);
                    return true;

                case "bgClr":
                    back ??= DrawingMlColors.ReadFirst(reader, theme);
                    return true;

                default:
                    return false;
            }
        });

        // Measured: without a colour of its own the dots are black and what is between them white, and a pattern
        // that names no kind is the lightest of the grids.
        Rgba? dots = front is null ? Rgba.Black : front.Value.Color;
        Rgba? between = back is null ? Rgba.White : back.Value.Color;
        return new FillStyle(
            FillKind.Pattern,
            null,
            dots,
            front is { UnappliedTransforms: true } || back is { UnappliedTransforms: true },
            front is { SubstitutedSystemColor: true } || back is { SubstitutedSystemColor: true })
        {
            Hatch = new ChartHatch(preset ?? "pct5", dots, between),
        };
    }

    /// <summary>Reads one <c>a:blipFill</c>, leaving the reader on its end tag.</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <param name="resolve">The image part that a relationship of the chart part names, or nothing.</param>
    /// <returns>The fill.</returns>
    internal static FillStyle Picture(XmlReader reader, Func<string, string?>? resolve)
    {
        string? part = null;
        GradientRectangle? crop = null;
        GradientRectangle? fill = null;
        ChartPictureTile? tile = null;
        int? alpha = null;
        bool other = false;

        ChartXml.Children(reader, () =>
        {
            switch (Name(reader))
            {
                case "blip":
                    part ??= reader.GetAttribute("embed", OoxmlNamespaces.OfficeDocumentRelationships) is { } embed
                        ? resolve?.Invoke(embed)
                        : null;
                    ChartXml.Children(reader, () =>
                    {
                        switch (Name(reader))
                        {
                            case "alphaModFix":
                                alpha = Math.Clamp(
                                    DrawingMlPercentage.Read(reader.GetAttribute("amt")) ?? DrawingMlColorTransforms.PercentageScale,
                                    0,
                                    DrawingMlColorTransforms.PercentageScale);
                                return false;

                            // What else belongs to the picture, such as an SVG beside it. No effect.
                            case "extLst":
                                return false;

                            default:
                                other = true;
                                return false;
                        }
                    });

                    return true;

                case "srcRect":
                    crop = Rectangle(reader);
                    return false;

                case "stretch":
                    ChartXml.Children(reader, () =>
                    {
                        fill ??= Name(reader) is "fillRect" ? Rectangle(reader) : null;
                        return false;
                    });

                    return true;

                case "tile":
                    tile = new ChartPictureTile(
                        (ChartXml.Number(reader.GetAttribute("tx")) ?? 0.0) / EmuPerPoint,
                        (ChartXml.Number(reader.GetAttribute("ty")) ?? 0.0) / EmuPerPoint,
                        Scale(reader.GetAttribute("sx")),
                        Scale(reader.GetAttribute("sy")),
                        reader.GetAttribute("algn"));
                    return false;

                default:
                    return false;
            }
        });

        return new FillStyle(FillKind.Picture, null, null, false, false)
        {
            Picture = new ChartPicture(
                part,
                Stated(crop) is { } sides ? new PictureCrop(sides.Left, sides.Top, sides.Right, sides.Bottom) : null,
                Stated(fill),
                tile,
                alpha < DrawingMlColorTransforms.PercentageScale ? alpha : null,
                other),
        };
    }

    private static double Scale(string? value) =>
        (DrawingMlPercentage.Read(value) ?? DrawingMlColorTransforms.PercentageScale) / (double)DrawingMlColorTransforms.PercentageScale;

    /// <summary>The four sides of an <c>a:fillToRect</c> or one of its kin; one that is not stated is 0.</summary>
    private static GradientRectangle Rectangle(XmlReader reader)
    {
        return new GradientRectangle(Side("l"), Side("t"), Side("r"), Side("b"));

        int Side(string name) => DrawingMlPercentage.Read(reader.GetAttribute(name)) ?? 0;
    }

    /// <summary>A rectangle whose four sides are 0, which Excel writes as an empty element, says nothing.</summary>
    private static GradientRectangle? Stated(GradientRectangle? rectangle) =>
        rectangle == default(GradientRectangle) ? null : rectangle;

    /// <summary>The local name of a DrawingML element, or <see langword="null"/> for any other.</summary>
    private static string? Name(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.DrawingMl, StringComparison.Ordinal) ? reader.LocalName : null;
}
