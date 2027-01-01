using System.Collections.Immutable;
using System.Numerics;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>The lines of a box; a side that nothing states is <see langword="null"/>.</summary>
/// <param name="Left">The left one.</param>
/// <param name="Top">The upper one.</param>
/// <param name="Right">The right one.</param>
/// <param name="Bottom">The lower one.</param>
internal readonly record struct SlicerLines(BorderEdge? Left, BorderEdge? Top, BorderEdge? Right, BorderEdge? Bottom);

/// <summary>How one part of a slicer or a timeline looks (FS-03 §14.2).</summary>
/// <param name="Font">Its font.</param>
/// <param name="Fill">What it is filled with, or <see langword="null"/> when nothing states it.</param>
/// <param name="Lines">The lines around it.</param>
internal sealed record SlicerLook(CellFont Font, DxfFill? Fill = null, SlicerLines Lines = default)
{
    /// <summary>
    /// This look under a part of the style: what the part states is its own, what it leaves out it has from here.
    /// </summary>
    /// <param name="part">The part's format, or <see langword="null"/> for a part the style leaves out.</param>
    /// <returns>The look of the part.</returns>
    internal SlicerLook Under(DxfRecord? part)
    {
        if (part is null)
        {
            return this;
        }

        DxfFont stated = part.Font ?? DxfFont.None;
        var font = new CellFont(
            new FontKey(
                CellFonts.NonBlank(stated.Name) ?? Font.Key.Family,
                stated.Bold ?? Font.Key.Bold,
                stated.Italic ?? Font.Key.Italic),
            CellFonts.Size(stated.SizePt) ?? Font.SizePt,
            stated.Color ?? Font.Color,
            stated.VertAlign ?? Font.VertAlign,
            stated.Underline ?? Font.Underline,
            stated.Strike ?? Font.Strike);

        DxfBorder lines = part.Border ?? DxfBorder.None;
        return new SlicerLook(
            font,
            SlicerInk.IsSeen(part.Fill) ? part.Fill : Fill,
            new SlicerLines(
                lines.Left ?? Lines.Left,
                lines.Top ?? Lines.Top,
                lines.Right ?? Lines.Right,
                lines.Bottom ?? Lines.Bottom));
    }
}

/// <summary>The looks of the parts of a slicer.</summary>
/// <param name="Whole">The slicer.</param>
/// <param name="Header">Its header.</param>
/// <param name="FullLine">Whether the line under the header goes from edge to edge.</param>
/// <param name="Selected">A button whose item is selected.</param>
/// <param name="SelectedNoData">A selected one without data.</param>
/// <param name="Unselected">A button whose item is not selected.</param>
/// <param name="UnselectedNoData">One of these without data.</param>
/// <param name="Known">Whether the style is one of the workbook's or one that comes with Excel.</param>
internal sealed record SlicerLooks(
    SlicerLook Whole,
    SlicerLook Header,
    bool FullLine,
    SlicerLook Selected,
    SlicerLook SelectedNoData,
    SlicerLook Unselected,
    SlicerLook UnselectedNoData,
    bool Known)
{
    /// <summary>The look of one button.</summary>
    /// <param name="button">The button.</param>
    /// <returns>The look.</returns>
    internal SlicerLook Of(SlicerButton button) => (button.Selected, button.HasData) switch
    {
        (true, true) => Selected,
        (true, false) => SelectedNoData,
        (false, true) => Unselected,
        _ => UnselectedNoData,
    };

    /// <summary>
    /// The looks on a sheet in black and white (measured, §5.5): the lines of the slicer and of its header are black, each
    /// in its own style, but one in the system's background; the fills, the texts and the buttons keep their colours.
    /// </summary>
    /// <returns>The looks.</returns>
    internal SlicerLooks InBlackAndWhite() => this with
    {
        Whole = Whole with { Lines = Black(Whole.Lines) },
        Header = Header with { Lines = Black(Header.Lines) },
    };

    private static SlicerLines Black(SlicerLines lines) => new(Black(lines.Left), Black(lines.Top), Black(lines.Right), Black(lines.Bottom));

    private static BorderEdge? Black(BorderEdge? edge) => edge is { IsBackground: false } ? edge with { Color = Rgba.Black } : edge;

    /// <summary>The looks of a slicer.</summary>
    /// <param name="styles">The styles of the workbook, with Excel's own among them.</param>
    /// <param name="name"><see cref="Slicer.Style"/>.</param>
    /// <param name="normal">The font of the workbook's Normal style, from which every part starts.</param>
    /// <returns>The looks.</returns>
    internal static SlicerLooks Of(SlicerStyles styles, string? name, CellFont normal)
    {
        // Measured: a name that is no slicer style gets the frame of Excel's first one, whatever the workbook's own
        // default is, and buttons with no look of their own.
        bool known = styles.Slicers.TryGetValue(name ?? styles.DefaultSlicerStyle, out SlicerStyle? style);
        if (!known)
        {
            style = styles.Slicers.GetValueOrDefault(SlicerStyles.FirstSlicerStyle);
            style = new SlicerStyle(style?.Whole, style?.Header, null, null, null, null);
        }

        SlicerLook whole = new SlicerLook(normal).Under(style!.Whole);

        // Measured: the line under a header that states neither a fill nor another side stops where the buttons do.
        DxfBorder? sides = style.Header?.Border;
        bool full = style.Header?.Fill is not null || (sides?.Left ?? sides?.Right ?? sides?.Top) is not null;

        // The fill of the slicer shows through a button without one; it is not painted a second time.
        SlicerLook under = whole with { Fill = null };
        return new SlicerLooks(
            whole,
            whole.Under(style.Header),
            full,
            under.Under(style.Selected),
            under.Under(style.SelectedNoData),
            under.Under(style.Unselected),
            under.Under(style.UnselectedNoData),
            known);
    }
}

/// <summary>The looks of the parts of a timeline.</summary>
/// <param name="Whole">The timeline.</param>
/// <param name="Header">Its header.</param>
/// <param name="SelectionLabel">The selection in words.</param>
/// <param name="Level">The name of the level.</param>
/// <param name="FirstLabel">The upper row above the blocks.</param>
/// <param name="SecondLabel">The lower one.</param>
/// <param name="SelectedBlock">A block inside the selection.</param>
/// <param name="UnselectedBlock">A block outside it.</param>
/// <param name="SelectedGap">The room between two selected blocks.</param>
/// <param name="Known">Whether the style is one of the workbook's or one that comes with Excel.</param>
internal sealed record TimelineLooks(
    SlicerLook Whole,
    SlicerLook Header,
    SlicerLook SelectionLabel,
    SlicerLook Level,
    SlicerLook FirstLabel,
    SlicerLook SecondLabel,
    SlicerLook SelectedBlock,
    SlicerLook UnselectedBlock,
    SlicerLook SelectedGap,
    bool Known)
{
    /// <summary>
    /// The font of every text of a timeline whose style names none: the one of a new workbook in Excel, whatever this
    /// workbook's own font is. Measured with four theme fonts and two Normal styles.
    /// </summary>
    internal const string Family = "Aptos Narrow";

    /// <summary>The size of the caption when the style states none.</summary>
    internal const double CaptionPt = 11.0;

    /// <summary>The size of the selection in words when the style states none.</summary>
    internal const double SelectionPt = 10.0;

    /// <summary>The size of the other texts when the style states none.</summary>
    internal const double LabelPt = 9.0;

    /// <summary>Whether its texts are such as were read off Excel's pages.</summary>
    internal bool IsMeasured =>
        TimelineRows.IsMeasured(Header.Font)
        && IsOwn(SelectionLabel, SelectionPt)
        && IsOwn(Level, LabelPt)
        && IsOwn(FirstLabel, LabelPt)
        && IsOwn(SecondLabel, LabelPt);

    /// <summary>Whether a label stands as high as in Excel's own styles; a bold or a slanted one does.</summary>
    private static bool IsOwn(SlicerLook label, double sizePt) =>
        label.Font.SizePt == sizePt && string.Equals(label.Font.Key.Family, Family, StringComparison.OrdinalIgnoreCase);

    /// <summary>The looks of a timeline.</summary>
    /// <param name="styles">The styles of the workbook, with Excel's own among them.</param>
    /// <param name="name"><see cref="Timeline.Style"/>.</param>
    /// <returns>The looks.</returns>
    internal static TimelineLooks Of(SlicerStyles styles, string? name)
    {
        // Measured: a name that is no timeline style gets the workbook's default.
        bool known = styles.Timelines.TryGetValue(name ?? styles.DefaultTimelineStyle, out TimelineStyle? style);
        style = known ? style : styles.Timelines.GetValueOrDefault(styles.DefaultTimelineStyle);
        style ??= styles.Timelines.GetValueOrDefault(SlicerStyles.FirstTimelineStyle);
        style ??= new TimelineStyle(null, null, null, null, null, null, null, null, null);

        return new TimelineLooks(
            Part(style.Whole, CaptionPt),
            Part(style.Header, CaptionPt),
            Part(style.SelectionLabel, SelectionPt),
            Part(style.Level, LabelPt),
            Part(style.FirstLabel, LabelPt),
            Part(style.SecondLabel, LabelPt),
            Part(style.SelectedBlock, LabelPt),
            Part(style.UnselectedBlock, LabelPt),
            Part(style.SelectedGap, LabelPt),
            known);

        // Measured: a part that states anything of a font has nothing of the whole one's, and one that states nothing has
        // all of it. No text of a timeline is underlined, struck through or raised, whatever the style says.
        SlicerLook Part(DxfRecord? part, double sizePt)
        {
            DxfFont stated = States(part?.Font) ? part!.Font! : style.Whole?.Font ?? DxfFont.None;
            return new SlicerLook(
                new CellFont(
                    new FontKey(CellFonts.NonBlank(stated.Name) ?? Family, stated.Bold ?? false, stated.Italic ?? false),
                    CellFonts.Size(stated.SizePt) ?? sizePt,
                    stated.Color,
                    VertAlignKind.Baseline,
                    UnderlineKind.None,
                    Strike: false),
                part?.Fill,
                Frame(part?.Border));
        }

        static bool States(DxfFont? font) => font is not null && font with { Family = null, Charset = null } != DxfFont.None;
    }

    /// <summary>
    /// The line around a part of a timeline. Measured: there is one where all four sides are the same thin line, and none
    /// where one of them differs in its colour or its kind, or is thicker or dashed.
    /// </summary>
    private static SlicerLines Frame(DxfBorder? border) =>
        border is { Left: { Style: BorderStyle.Thin } side } && side == border.Top && side == border.Right && side == border.Bottom
            ? new SlicerLines(side, side, side, side)
            : default;
}

/// <summary>Draws the fills and the lines of slicers and timelines, in points of the page (FS-03 §14.2).</summary>
/// <remarks>
/// A line is as wide on a page at 50 % as on one at 100 %, where everything else of the slicer shrinks. So nothing
/// here knows of a scale.
/// </remarks>
internal static class SlicerInk
{
    /// <summary>How far the ink of a line reaches from the box it belongs to, and more.</summary>
    internal const double Reach = 3.0;

    /// <summary>White: what Excel lays under every slicer.</summary>
    internal static readonly uint White = Rgba.White.Value;

    /// <summary>Whether a format draws a line there.</summary>
    /// <param name="edge">The side.</param>
    /// <returns><see langword="false"/> for a side that is not stated or states no line.</returns>
    internal static bool IsDrawn(BorderEdge? edge) => edge is { IsDrawn: true };

    /// <summary>Whether a fill is a gradient that changes its colour.</summary>
    /// <param name="fill">The fill.</param>
    /// <returns><see langword="false"/> for one that is one box in one colour.</returns>
    internal static bool HasBands(DxfFill fill) =>
        fill.Gradient is { } gradient && gradient.Stops.Any(stop => stop.Color != gradient.Stops[0].Color);

    /// <summary>
    /// Whether a fill shows on a button. Measured: one of the kind <c>none</c> and one that states its first colour alone
    /// do not, and the slicer behind the button is seen.
    /// </summary>
    /// <param name="fill">The fill, or <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> for a colour, a pattern or a gradient.</returns>
    internal static bool IsSeen(DxfFill? fill) =>
        fill is { Gradient.Stops.Count: > 0 } or { Pattern: null or PatternType.Solid, Background: not null } || HasPattern(fill);

    /// <summary>Whether a fill is a pattern of two colours.</summary>
    /// <param name="fill">The fill, or <see langword="null"/> for none.</param>
    /// <returns><see langword="false"/> for one that is one colour, a gradient or nothing.</returns>
    internal static bool HasPattern(DxfFill? fill) =>
        fill is { Gradient: null, Pattern: not (null or PatternType.None or PatternType.Solid) };

    /// <summary>
    /// Fills a rectangle. What has no colour is white, also one that states its first colour alone; a pattern is the
    /// mixture of its two colours.
    /// </summary>
    /// <param name="into">The ops, in paint order.</param>
    /// <param name="box">The rectangle.</param>
    /// <param name="fill">The fill.</param>
    /// <param name="straight">
    /// Whether a gradient is straight lines from stop to stop, as Excel writes each one of a slicer; those of a timeline
    /// are mixed as a shape's (measured).
    /// </param>
    internal static void Fill(List<IrOp> into, IrRect box, DxfFill? fill, bool straight)
    {
        if (!(box.W > 0.0) || !(box.H > 0.0))
        {
            return;
        }

        switch (fill)
        {
            case { Gradient: { Stops.Count: > 0 } gradient } when HasBands(fill):
                Gradient(into, box, gradient, straight);
                break;

            // Excel's own styles give the periods that are not selected one from grey to the same grey.
            case { Gradient: { Stops.Count: > 0 } plain }:
                into.Add(new IrFillRectOp(box, plain.Stops[0].Color.Value));
                break;

            case { Pattern: null or PatternType.Solid }:
                into.Add(new IrFillRectOp(box, (fill.Background ?? Rgba.White).Value));
                break;

            case { Pattern: PatternType pattern } when pattern != PatternType.None:
                into.Add(new IrFillRectOp(box, Mixed(pattern, fill.Foreground ?? Rgba.Black, fill.Background ?? Rgba.White).Value));
                break;

            default:
                into.Add(new IrFillRectOp(box, White));
                break;
        }
    }

    /// <summary>Draws the lines around a box.</summary>
    /// <param name="into">The ops, in paint order.</param>
    /// <param name="box">The box.</param>
    /// <param name="lines">Its lines.</param>
    internal static void Box(List<IrOp> into, IrRect box, SlicerLines lines)
    {
        double left = box.X;
        double top = box.Y;
        double right = box.X + box.W;
        double bottom = box.Y + box.H;
        Vertical(into, left + Near(lines.Left), top, bottom, lines.Left);
        Vertical(into, right - Far(lines.Right), top, bottom, lines.Right);
        Horizontal(into, top + Near(lines.Top), left, right, lines.Top);
        Horizontal(into, bottom - Far(lines.Bottom), left, right, lines.Bottom);
    }

    /// <summary>Draws one line across.</summary>
    /// <param name="into">The ops, in paint order.</param>
    /// <param name="y">Where its middle is.</param>
    /// <param name="from">Where it begins.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="edge">The line.</param>
    internal static void Horizontal(List<IrOp> into, double y, double from, double to, BorderEdge? edge) =>
        Draw(into, BorderTrack.Horizontal(y), from, to, edge);

    /// <summary>Draws one line down.</summary>
    /// <param name="into">The ops, in paint order.</param>
    /// <param name="x">Where its middle is.</param>
    /// <param name="from">Where it begins.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="edge">The line.</param>
    internal static void Vertical(List<IrOp> into, double x, double from, double to, BorderEdge? edge) =>
        Draw(into, BorderTrack.Vertical(x), from, to, edge);

    /// <summary>How far inside the box the middle of its left and of its upper line runs.</summary>
    /// <param name="edge">The line.</param>
    /// <returns>The distance, measured at every width a line can have.</returns>
    internal static double Near(BorderEdge? edge) => edge?.Style switch
    {
        BorderStyle.Hair => 0.54,
        BorderStyle.Thin or BorderStyle.Dotted or BorderStyle.Dashed or BorderStyle.DashDot or BorderStyle.DashDotDot => 0.48,
        null or BorderStyle.None => 0.0,
        _ => 1.20,
    };

    /// <summary>The same for the right and the lower line.</summary>
    /// <param name="edge">The line.</param>
    /// <returns>The distance.</returns>
    internal static double Far(BorderEdge? edge) => edge?.Style switch
    {
        BorderStyle.Hair => 0.30,
        null or BorderStyle.None => 0.0,
        BorderStyle.Thick or BorderStyle.Double => 1.20,
        _ => 0.48,
    };

    private static void Draw(List<IrOp> into, BorderTrack track, double from, double to, BorderEdge? edge)
    {
        if (IsDrawn(edge) && to > from)
        {
            BorderStroke.Of(edge!.Style, 1.0).Draw(into, track, _ => (from, to), (edge.Color ?? Rgba.Black).Value);
        }
    }

    /// <summary>The colour of a pattern seen from afar: each of its colours for as many of the 64 dots as it has.</summary>
    private static Rgba Mixed(PatternType pattern, Rgba foreground, Rgba background)
    {
        double share = BitOperations.PopCount(PatternFills.Tile(pattern)) / 64.0;
        return Rgba.FromRgb(
            Channel(foreground.R, background.R), Channel(foreground.G, background.G), Channel(foreground.B, background.B));

        byte Channel(byte front, byte back) =>
            (byte)Math.Round((front * share) + (back * (1.0 - share)), MidpointRounding.AwayFromZero);
    }

    private static void Gradient(List<IrOp> into, IrRect box, Fill.Gradient gradient, bool straight)
    {
        ImmutableArray<GradientBandStop> stops =
            [.. gradient.Stops.Select(static stop => new GradientBandStop(stop.Position, stop.Color))];
        GradientBandLayout layout = gradient.Type == GradientType.Path
            ? new GradientBandLayout.Concentric(
                new GradientInsets(gradient.Left, gradient.Top, 1.0 - gradient.Right, 1.0 - gradient.Bottom))
            : new GradientBandLayout.Linear(gradient.Degree * DegreeTrig.UnitsPerDegree, Scaled: false);
        ImmutableArray<(double X, double Y)> outline =
            [(box.X, box.Y), (box.X + box.W, box.Y), (box.X + box.W, box.Y + box.H), (box.X, box.Y + box.H)];
        foreach (GradientBand band in GradientBands.Band(new BandedGradient(stops, layout, straight), box, [outline], GradientBands.ShapeCount))
        {
            List<IrPathSeg> path = [];
            foreach (ImmutableArray<(double X, double Y)> polygon in band.Painted.IsDefault ? [] : band.Painted)
            {
                char command = 'M';
                foreach ((double x, double y) in polygon)
                {
                    path.Add(new IrPathSeg(command, [x, y]));
                    command = 'L';
                }

                path.Add(new IrPathSeg('Z', []));
            }

            if (path.Count > 0)
            {
                into.Add(new IrFillPathOp(path, band.Color.Value, IrFillRule.Nonzero));
            }
        }
    }
}
