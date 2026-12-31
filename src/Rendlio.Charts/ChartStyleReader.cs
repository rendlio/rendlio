using System.Collections.Immutable;
using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Charts;

/// <summary>
/// The DrawingML a chart part embeds: <c>c:spPr</c>'s fill and outline, <c>c:txPr</c>'s text
/// defaults, and the runs of a <c>c:rich</c> title (FS-05 §7, §10).
/// </summary>
/// <remarks>
/// <para><b>Colours go through <see cref="DrawingMlColors"/> and nowhere else.</b> That type is
/// FS-01 §6.7's ladder, kind-agnostic on purpose, and it is what carries the
/// <c>UnappliedTransforms</c> flag out of a colour whose <c>a:satMod</c> §6.7
/// names without a formula, and the <c>SubstitutedSystemColor</c> flag out of an <c>a:sysClr</c>
/// name §6.7.2 does not carry. Both travel onto the records this reader builds, because the module
/// that paints a colour is the one that owes the report entry for it (FS-00 §3 R2). A second
/// resolution here would be free to disagree with it on exactly the themed fills FS-05 §7's accent
/// cycle is about.</para>
/// <para><b>Units are FS-00 §6's the moment they leave the file.</b> DrawingML measures line
/// widths in EMU, text in hundredths of a point and rotation in 60 000ths of a degree; each is
/// converted here, so nothing downstream of this reader carries a DrawingML unit and no consumer
/// has to know which one an attribute was in.</para>
/// </remarks>
internal static class ChartStyleReader
{
    /// <summary>FS-00 §6's <c>pt = emu / 12700</c>, for <c>a:ln/@w</c>.</summary>
    private const double EmuPerPoint = 12700.0;

    /// <summary>DrawingML's <c>@sz</c> is hundredths of a point (<c>ST_TextFontSize</c>).</summary>
    private const double HundredthsPerPoint = 100.0;

    /// <summary>DrawingML's <c>@rot</c> is 60 000ths of a degree (<c>ST_Angle</c>).</summary>
    private const double UnitsPerDegree = 60000.0;

    /// <summary>Reads one <c>c:spPr</c>, leaving the reader on its end tag.</summary>
    /// <param name="reader">A reader positioned on the shape-properties element.</param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <param name="onEffect">Told when the properties state an effect: a shadow, a glow, a bevel.</param>
    /// <returns>
    /// The fill and the outline the element states, each <see langword="null"/> when it states
    /// none.
    /// </returns>
    internal static (FillStyle? Fill, LineStyle? Line) ReadShapeProperties(
        XmlReader reader,
        ResolvedTheme? theme,
        Action? onEffect = null)
    {
        FillStyle? fill = null;
        LineStyle? line = null;

        ChartXml.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            if (string.Equals(reader.LocalName, "ln", StringComparison.Ordinal))
            {
                line ??= ReadLine(reader, theme);
                return true;
            }

            // An empty a:effectLst states that there is no effect; only what stands in it is one.
            if (reader.LocalName is "effectLst" or "effectDag" or "scene3d" or "sp3d")
            {
                bool any = reader.LocalName is "sp3d" && !reader.IsEmptyElement;
                ChartXml.Children(reader, () =>
                {
                    any |= reader.LocalName is not ("camera" or "lightRig");
                    return false;
                });

                if (any)
                {
                    onEffect?.Invoke();
                }

                return true;
            }

            // The first fill wins. A CT_ShapeProperties declares exactly one, so "first" and
            // "only" coincide on valid markup; taking the first makes the reading a decision
            // rather than an accident of which child the loop saw last, the same rule
            // DrawingMlColors.ReadFirst states for a colour.
            if (fill is null && Kind(reader.LocalName) is { } kind)
            {
                fill = ReadFill(reader, kind, theme);
                return true;
            }

            return false;
        });

        return (fill, line);
    }

    /// <summary>Reads one <c>a:ln</c>, leaving the reader on its end tag.</summary>
    /// <param name="reader">A reader positioned on the outline element.</param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <returns>The outline.</returns>
    internal static LineStyle ReadLine(XmlReader reader, ResolvedTheme? theme)
    {
        // @w is EMU in the schema and points everywhere past this reader (FS-00 §6).
        double? width = ChartXml.Integer(reader.GetAttribute("w")) is { } emu
            ? emu / EmuPerPoint
            : null;

        bool flat = reader.GetAttribute("cap") is "flat";
        bool simplified = reader.GetAttribute("cmpd") is { } compound && compound is not "sng";

        FillStyle? fill = null;
        IReadOnlyList<double>? dash = null;
        bool preset = false;

        ChartXml.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            if (fill is null && Kind(reader.LocalName) is { } kind)
            {
                fill = ReadFill(reader, kind, theme);
                return true;
            }

            switch (reader.LocalName)
            {
                case "prstDash":
                    if (DrawingMlDashes.TryPattern(reader.GetAttribute("val"), out ImmutableArray<double> pattern) && !pattern.IsEmpty)
                    {
                        dash = pattern;
                        preset = true;
                    }

                    return false;

                case "custDash":
                    dash = ReadCustomDash(reader);
                    return true;

                case "headEnd" or "tailEnd":
                    simplified |= reader.GetAttribute("type") is { } end && end is not "none";
                    return false;

                default:
                    return false;
            }
        });

        // A line whose colour is wholly transparent is no line: some writers turn one off that way. One of
        // several colours is drawn in the first of them, as a fill is.
        Rgba? color = fill?.Solid ?? fill?.FirstStopOrForeground;
        simplified |= fill is { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture };
        return new LineStyle(
            color,
            width,
            fill is { Kind: FillKind.None } || color is { A: 0 },
            fill?.UnappliedTransforms ?? false,
            fill?.SubstitutedSystemColor ?? false)
        {
            FillUnstated = fill is null,
            Dash = dash,
            PresetDash = preset,
            FlatCap = flat,
            Simplified = simplified,
        };
    }

    /// <summary>
    /// Reads an <c>a:custDash</c>: each <c>a:ds</c> is a length drawn (<c>@d</c>) and one left out
    /// (<c>@sp</c>), in thousandths of a percent of the line's width.
    /// </summary>
    /// <returns>The pattern, or <see langword="null"/> when a length is missing or negative.</returns>
    private static List<double>? ReadCustomDash(XmlReader reader)
    {
        List<double> pattern = [];
        bool readable = true;
        ChartXml.Children(reader, () =>
        {
            if (IsDrawingMl(reader) && reader.LocalName is "ds")
            {
                Add(DrawingMlPercentage.Read(reader.GetAttribute("d")));
                Add(DrawingMlPercentage.Read(reader.GetAttribute("sp")));
            }

            return false;
        });

        return readable && pattern.Exists(static length => length > 0.0) ? pattern : null;

        void Add(int? length)
        {
            readable &= length >= 0;
            pattern.Add((length ?? 0) / (double)DrawingMlColorTransforms.PercentageScale);
        }
    }

    /// <summary>Reads one fill element, leaving the reader on its end tag.</summary>
    /// <param name="reader">A reader positioned on the fill element.</param>
    /// <param name="kind">Which fill it is, from <see cref="Kind"/>.</param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <returns>The fill.</returns>
    /// <remarks>
    /// FS-05 §7 renders a gradient as its <b>first stop</b> and a pattern as its <b>foreground</b>,
    /// each with W4015. Both are read here as the colour the renderer will need — the first
    /// <c>a:gs</c> in document order for a gradient, the <c>a:fgClr</c> by name for a pattern. The
    /// pattern's is taken by name rather than by position because <c>a:bgClr</c> is a sibling of
    /// the same shape, and "the first colour" would be the wrong one on a file that writes them
    /// out of schema order.
    /// </remarks>
    internal static FillStyle ReadFill(XmlReader reader, FillKind kind, ResolvedTheme? theme)
    {
        switch (kind)
        {
            case FillKind.Solid:
                DrawingMlColor solid = DrawingMlColors.ReadFirst(reader, theme);
                return new FillStyle(
                    kind,
                    solid.Color,
                    null,
                    solid.UnappliedTransforms,
                    solid.SubstitutedSystemColor);

            case FillKind.Gradient:
                DrawingMlColor stop = FirstDescendant(reader, "gs", theme);
                return new FillStyle(
                    kind,
                    null,
                    stop.Color,
                    stop.UnappliedTransforms,
                    stop.SubstitutedSystemColor);

            case FillKind.Pattern:
                DrawingMlColor foreground = FirstDescendant(reader, "fgClr", theme);
                return new FillStyle(
                    kind,
                    null,
                    foreground.Color,
                    foreground.UnappliedTransforms,
                    foreground.SubstitutedSystemColor);

            default:
                // a:noFill, a:blipFill, a:grpFill — none of them states a colour. The element is
                // still consumed, because the caller's walk owns the end-tag contract.
                ChartXml.Skip(reader);
                return new FillStyle(kind, null, null, false, false);
        }
    }

    /// <summary>
    /// Reads one <c>c:txPr</c> — <c>a:bodyPr/@rot</c> and the first <c>a:defRPr</c> under it.
    /// </summary>
    /// <param name="reader">A reader positioned on the text-properties element.</param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <param name="body">Told what its <c>a:bodyPr</c> states.</param>
    /// <returns>The properties, or <see langword="null"/> when the element states none of them.</returns>
    /// <remarks>
    /// The <em>first</em> <c>a:defRPr</c>: a <c>c:txPr</c>'s paragraphs are one text body and
    /// FS-05 §7 treats it as one set of defaults, so a body whose second paragraph disagrees with
    /// its first states nothing §7 has a rule for and the first is what it asked for first.
    /// </remarks>
    internal static TextProps? ReadTextProperties(XmlReader reader, ResolvedTheme? theme, Action<TextBody>? body = null)
    {
        double? rotation = null;
        TextProps? run = null;

        ChartXml.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            if (string.Equals(reader.LocalName, "bodyPr", StringComparison.Ordinal))
            {
                rotation = ChartXml.Integer(reader.GetAttribute("rot")) is { } units
                    ? units / UnitsPerDegree
                    : null;
                body?.Invoke(ReadBody(reader));
                return false;
            }

            if (run is null && string.Equals(reader.LocalName, "p", StringComparison.Ordinal))
            {
                run = ReadParagraphDefaults(reader, theme);
                return true;
            }

            return false;
        });

        return run is null
            ? rotation is null ? null : new TextProps(null, null, null, null, null, rotation, false, false)
            : run with { RotationDeg = rotation };
    }

    /// <summary>
    /// Reads the runs of a <c>c:rich</c>, flattened across its paragraphs in document order.
    /// </summary>
    /// <param name="reader">A reader positioned on the rich-text element.</param>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <param name="turn">Told the turn its <c>a:bodyPr</c> states (<see cref="ChartTitle.TurnDeg"/>).</param>
    /// <param name="fields">Whether an <c>a:fld</c> is a run too, marked as the field it is — a data label's text.</param>
    /// <param name="body">Told what its <c>a:bodyPr</c> states.</param>
    /// <returns>The runs; empty when the element carries none.</returns>
    /// <remarks>
    /// In a title <c>a:r</c> children only. An <c>a:fld</c> carries an <c>a:t</c> too, but it is a field whose
    /// text a producer cached rather than text the file states, and FS-05 §4.2 says "text from
    /// <c>c:title/c:tx/c:rich</c> runs" — so reading one would put a stale cached value on the
    /// page under a rule that does not name it (FS-05 <b>Open 16</b>).
    /// </remarks>
    internal static IReadOnlyList<ChartTextRun> ReadRichText(XmlReader reader, ResolvedTheme? theme, Action<double?>? turn = null, bool fields = false, Action<TextBody>? body = null)
    {
        List<ChartTextRun> runs = [];

        ChartXml.Children(reader, () =>
        {
            if (IsDrawingMl(reader) && reader.LocalName is "bodyPr")
            {
                turn?.Invoke(ReadTurn(reader));
                body?.Invoke(ReadBody(reader));
                return false;
            }

            if (!IsDrawingMl(reader) || !string.Equals(reader.LocalName, "p", StringComparison.Ordinal))
            {
                return false;
            }

            if (runs.Count > 0)
            {
                // A paragraph is a line of its own.
                runs.Add(runs[^1] with { Text = "\n" });
            }

            TextProps? defaults = null;
            bool stated = false;
            int before = runs.Count;
            ChartXml.Children(reader, () =>
            {
                if (IsDrawingMl(reader) && string.Equals(reader.LocalName, "pPr", StringComparison.Ordinal))
                {
                    ChartXml.Children(reader, () =>
                    {
                        if (!IsDrawingMl(reader) || !string.Equals(reader.LocalName, "defRPr", StringComparison.Ordinal))
                        {
                            return false;
                        }

                        defaults = ReadRunProperties(reader, theme);
                        stated = true;
                        return true;
                    });

                    return true;
                }

                if (IsDrawingMl(reader) && string.Equals(reader.LocalName, "br", StringComparison.Ordinal))
                {
                    runs.Add((runs.Count > 0 ? runs[^1] : new ChartTextRun(string.Empty, null)) with { Text = "\n" });
                    return false;
                }

                string? field = fields && IsDrawingMl(reader) && reader.LocalName is "fld" ? reader.GetAttribute("type") ?? string.Empty : null;
                if (field is null && (!IsDrawingMl(reader) || !string.Equals(reader.LocalName, "r", StringComparison.Ordinal)))
                {
                    return false;
                }

                ChartTextRun run = ReadRun(reader, theme);
                runs.Add(run with { Props = Over(run.Props, defaults), HasParagraphDefaults = stated, Field = field });
                return true;
            });

            if (runs.Count == before && before > 0)
            {
                runs.RemoveAt(before - 1);
            }

            return true;
        });

        return runs;
    }

    /// <summary>What an <c>a:bodyPr</c> says of how a data label's text stands in its box.</summary>
    private static TextBody ReadBody(XmlReader reader) =>
        new(StatedTurn(reader), reader.GetAttribute("vert"), reader.GetAttribute("wrap") is "none");

    /// <summary>
    /// The turn an <c>a:bodyPr</c> states: its <c>@rot</c> — but an angle past a quarter turn, which is what
    /// Excel's own <c>-60000000</c> is, states none — and the quarter turn a <c>@vert</c> adds.
    /// </summary>
    private static double? ReadTurn(XmlReader reader)
    {
        double? turn = StatedTurn(reader);
        return reader.GetAttribute("vert") switch
        {
            null or "horz" => turn,
            "vert" => (turn ?? 0.0) + 90.0,
            "vert270" => (turn ?? 0.0) - 90.0,
            _ => double.NaN,
        };
    }

    /// <summary>An <c>a:bodyPr</c>'s <c>@rot</c> in degrees, or <see langword="null"/> for none and for one past a quarter turn.</summary>
    private static double? StatedTurn(XmlReader reader) =>
        ChartXml.Integer(reader.GetAttribute("rot")) / UnitsPerDegree is { } turn && Math.Abs(turn) <= 90.0 ? turn : null;

    /// <summary>A run's own properties over its paragraph's, attribute by attribute.</summary>
    private static TextProps? Over(TextProps? own, TextProps? defaults)
    {
        if (own is null || defaults is null)
        {
            return own ?? defaults;
        }

        return new TextProps(
            own.Family ?? defaults.Family,
            own.SizePt ?? defaults.SizePt,
            own.Bold ?? defaults.Bold,
            own.Italic ?? defaults.Italic,
            own.Color ?? defaults.Color,
            own.RotationDeg ?? defaults.RotationDeg,
            own.Color is null ? defaults.UnappliedTransforms : own.UnappliedTransforms,
            own.Color is null ? defaults.SubstitutedSystemColor : own.SubstitutedSystemColor)
        {
            Decorated = own.Decorated ?? defaults.Decorated,
            KerningPt = own.KerningPt ?? defaults.KerningPt,
        };
    }

    /// <summary>Which fill element a local name is, or <see langword="null"/> when it is not one.</summary>
    /// <param name="localName">A DrawingML element's local name.</param>
    /// <returns>The kind, or <see langword="null"/>.</returns>
    /// <remarks>
    /// <c>a:grpFill</c> — "inherit the group's fill" — is <see cref="FillKind.Unknown"/> rather
    /// than absent: the element states that a fill exists and this module cannot say which, which
    /// is a different claim from a <c>c:spPr</c> that states no fill at all.
    /// </remarks>
    internal static FillKind? Kind(string localName) => localName switch
    {
        "noFill" => FillKind.None,
        "solidFill" => FillKind.Solid,
        "gradFill" => FillKind.Gradient,
        "pattFill" => FillKind.Pattern,
        "blipFill" => FillKind.Picture,
        "grpFill" => FillKind.Unknown,
        _ => null,
    };

    private static bool IsDrawingMl(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.DrawingMl, StringComparison.Ordinal);

    /// <summary>The colour of the first descendant element with a given local name.</summary>
    private static DrawingMlColor FirstDescendant(XmlReader reader, string localName, ResolvedTheme? theme)
    {
        if (reader.IsEmptyElement)
        {
            return DrawingMlColor.None;
        }

        DrawingMlColor found = DrawingMlColor.None;
        bool taken = false;
        int depth = reader.Depth;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (taken
                || reader.NodeType != XmlNodeType.Element
                || !IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, localName, StringComparison.Ordinal))
            {
                continue;
            }

            taken = true;
            found = DrawingMlColors.ReadFirst(reader, theme);
        }

        return found;
    }

    /// <summary>Reads one <c>a:p</c>, taking its <c>a:pPr/a:defRPr</c>.</summary>
    private static TextProps? ReadParagraphDefaults(XmlReader reader, ResolvedTheme? theme)
    {
        TextProps? props = null;

        ChartXml.Children(reader, () =>
        {
            if (!IsDrawingMl(reader) || !string.Equals(reader.LocalName, "pPr", StringComparison.Ordinal))
            {
                return false;
            }

            ChartXml.Children(reader, () =>
            {
                if (props is not null
                    || !IsDrawingMl(reader)
                    || !string.Equals(reader.LocalName, "defRPr", StringComparison.Ordinal))
                {
                    return false;
                }

                props = ReadRunProperties(reader, theme);
                return true;
            });

            return true;
        });

        return props;
    }

    /// <summary>Reads one <c>a:r</c> — its <c>a:rPr</c> and the text of its <c>a:t</c>.</summary>
    private static ChartTextRun ReadRun(XmlReader reader, ResolvedTheme? theme)
    {
        TextProps? props = null;
        var text = new StringBuilder();

        ChartXml.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case "rPr":
                    props ??= ReadRunProperties(reader, theme);
                    return true;

                case "t":
                    // Concatenated rather than replaced: a run's text is one string however many
                    // text nodes an entity reference or a CDATA section splits it into. A run of nothing but a
                    // blank, or of a new line, is what stands between two others.
                    GuardedXml.AppendText(reader, text, ChartXml.Text(reader, blanks: true));
                    return true;

                default:
                    return false;
            }
        });

        return new ChartTextRun(text.ToString(), props);
    }

    /// <summary>Reads one <c>a:rPr</c> or <c>a:defRPr</c>, leaving the reader on its end tag.</summary>
    private static TextProps ReadRunProperties(XmlReader reader, ResolvedTheme? theme)
    {
        double? size = ChartXml.Integer(reader.GetAttribute("sz")) is { } hundredths
            ? hundredths / HundredthsPerPoint
            : null;
        bool? bold = Boolean(reader.GetAttribute("b"));
        bool? italic = Boolean(reader.GetAttribute("i"));

        bool? decorated = Decorated(reader);
        double? kerning = ChartXml.Integer(reader.GetAttribute("kern")) / HundredthsPerPoint;

        string? family = null;
        DrawingMlColor color = DrawingMlColor.None;
        bool colorTaken = false;

        ChartXml.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case "latin":
                    family ??= reader.GetAttribute("typeface");
                    return false;

                case "solidFill":
                    if (!colorTaken)
                    {
                        colorTaken = true;
                        color = DrawingMlColors.ReadFirst(reader, theme);
                        return true;
                    }

                    return false;

                case "ln":
                    decorated |= ReadLine(reader, theme) is { NoLine: false, FillUnstated: false };
                    return true;

                case "gradFill" or "pattFill" or "blipFill" or "noFill":
                    decorated = true;
                    return false;

                default:
                    return false;
            }
        });

        return new TextProps(
            family,
            size,
            bold,
            italic,
            color.Color,
            null,
            color.UnappliedTransforms,
            color.SubstitutedSystemColor)
        {
            Decorated = decorated,
            KerningPt = kerning,
        };
    }

    /// <summary>What the attributes of a run say about <see cref="TextProps.Decorated"/>.</summary>
    /// <remarks>
    /// Excel writes <c>u="none" strike="noStrike" baseline="0"</c> on every text of a styled chart, which
    /// states that there is nothing; in a strict workbook the last is <c>baseline="0%"</c>.
    /// </remarks>
    private static bool? Decorated(XmlReader reader)
    {
        bool? decorated = null;
        foreach ((string attribute, string nothing) in new[] { ("u", "none"), ("strike", "noStrike"), ("cap", "none"), ("spc", "0") })
        {
            if (reader.GetAttribute(attribute) is { } value)
            {
                decorated = decorated == true || !string.Equals(value, nothing, StringComparison.Ordinal);
            }
        }

        if (reader.GetAttribute("baseline") is { } baseline)
        {
            decorated = decorated == true || DrawingMlPercentage.Read(baseline) != 0;
        }

        return decorated;
    }

    /// <summary>An <c>xsd:boolean</c> attribute, case-sensitive (XML Schema Part 2 §3.2.2).</summary>
    private static bool? Boolean(string? value) => value switch
    {
        "1" or "true" => true,
        "0" or "false" => false,
        _ => null,
    };
}
