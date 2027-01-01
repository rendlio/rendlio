using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>One stop of a gradient as <see cref="GradientBands"/> reads it.</summary>
/// <param name="Position">
/// Where the stop sits along the colour band, in <c>[0, 1]</c>: 0 is the band's beginning and 1 its
/// end — ECMA-376 Part 1 §20.1.8.36's "[0%, 100%], which corresponds to the beginning and the end of
/// the color band respectively", and FS-01 §6.5's <c>@position</c> <c>0..1</c>.
/// </param>
/// <param name="Color">The stop's colour, its alpha included.</param>
internal readonly record struct GradientBandStop(double Position, Rgba Color);

/// <summary>
/// Four insets of a rectangle, as fractions of its width and height and positive inward — the form
/// <c>a:fillToRect</c> (ECMA-376 Part 1 §20.1.8.31) and <c>a:tileRect</c> (§20.1.8.59) both state
/// their rectangle in.
/// </summary>
/// <param name="Left">The left edge's inset, as a fraction of the width; negative is an outset.</param>
/// <param name="Top">The top edge's inset, as a fraction of the height.</param>
/// <param name="Right">The right edge's inset, measured from the right edge.</param>
/// <param name="Bottom">The bottom edge's inset, measured from the bottom edge.</param>
internal readonly record struct GradientInsets(double Left, double Top, double Right, double Bottom)
{
    /// <summary>The rectangle these insets cut out of <paramref name="rectangle"/>.</summary>
    /// <param name="rectangle">The rectangle the insets are fractions of.</param>
    /// <returns>
    /// The inset rectangle, or <see langword="null"/> when an edge is not a finite number. A pair of
    /// edges that cross — a left inset and a right inset summing past the whole width — is read as
    /// the rectangle between the two edges as they stand, because each edge is stated on its own
    /// (§20.1.8.31: "Each edge … is defined by a percentage offset from the corresponding edge") and
    /// the four of them still bound a region.
    /// </returns>
    internal IrRect? Of(IrRect rectangle)
    {
        double left = rectangle.X + (Left * rectangle.W);
        double right = rectangle.X + rectangle.W - (Right * rectangle.W);
        double top = rectangle.Y + (Top * rectangle.H);
        double bottom = rectangle.Y + rectangle.H - (Bottom * rectangle.H);

        if (!double.IsFinite(left) || !double.IsFinite(right) || !double.IsFinite(top) || !double.IsFinite(bottom))
        {
            return null;
        }

        return new IrRect(
            Math.Min(left, right),
            Math.Min(top, bottom),
            Math.Abs(right - left),
            Math.Abs(bottom - top));
    }
}

/// <summary>
/// How a gradient's bands are laid out — the two constructions FS-01 §6.5 names and FS-19
/// §4 takes over: strips across an axis, and concentric bands toward a focus.
/// </summary>
/// <remarks>
/// The hierarchy is closed, as <see cref="GradientShading"/> is for the markup: <c>a:lin</c> and
/// <c>a:path</c>, with its three contours, are what the schema admits for a shape, and SpreadsheetML's
/// <c>@type</c> admits <c>linear</c> and <c>path</c> for a cell.
/// </remarks>
internal abstract record GradientBandLayout
{
    private protected GradientBandLayout()
    {
    }

    /// <summary>
    /// Strips perpendicular to the gradient vector — an <c>a:lin</c>, or a cell's
    /// <c>@type="linear"</c>.
    /// </summary>
    /// <param name="Angle">
    /// The angle, in 60000ths of a degree, measured clockwise — ECMA-376 Part 1 §20.1.8.41's
    /// <c>@ang</c> and its unit, <c>ST_PositiveFixedAngle</c> (§20.1.10.44). A cell's
    /// <c>@degree</c> is the same quantity in whole degrees and is multiplied by
    /// <see cref="DegreeTrig.UnitsPerDegree"/> to reach this unit.
    /// </param>
    /// <param name="Scaled">
    /// §20.1.8.41's <c>@scaled</c>: whether the gradient vector is scaled by the rectangle's width
    /// and height before it is used.
    /// </param>
    internal sealed record Linear(double Angle, bool Scaled) : GradientBandLayout;

    /// <summary>
    /// Concentric rectangles from a focus out to the rectangle the gradient is laid over — an
    /// <c>a:path</c>, or a cell's <c>@type="path"</c>.
    /// </summary>
    /// <param name="Focus">
    /// The focus as insets of that rectangle: <c>a:fillToRect</c>'s own form (§20.1.8.31). A cell's
    /// <c>@left</c>/<c>@top</c> are already insets in this sense, and its <c>@right</c>/<c>@bottom</c>
    /// — positions measured from the left and the top — become <c>1 − right</c> and
    /// <c>1 − bottom</c>.
    /// </param>
    internal sealed record Concentric(GradientInsets Focus) : GradientBandLayout;

    /// <summary>Circles about the rectangle's middle, the last through its corners. No bands: a <see cref="GradientField"/>.</summary>
    internal sealed record Circular : GradientBandLayout;

    /// <summary>
    /// The outline itself, smaller and smaller about a point. No bands: a <see cref="GradientField"/>.
    /// </summary>
    /// <param name="Outline">The outline, in the target's frame.</param>
    /// <param name="X">The abscissa of the point, in the same frame.</param>
    /// <param name="Y">Its ordinate.</param>
    internal sealed record Contoured(
        ImmutableArray<ImmutableArray<(double X, double Y)>> Outline, double X, double Y) : GradientBandLayout;
}

/// <summary>A gradient as <see cref="GradientBands"/> takes it: its stops and its layout.</summary>
/// <param name="Stops">
/// The usable stops, in any order — <see cref="GradientBands"/> orders them itself (FS-01
/// <b>OPEN-29 (g)</b>). At least one, every position in <c>[0, 1]</c>.
/// </param>
/// <param name="Layout">How the bands are laid out.</param>
/// <param name="Straight">
/// Whether the colours run in straight lines from stop to stop whatever the stops are, as they do in a cell.
/// </param>
/// <remarks>
/// <b>Two opaque stops, at the two ends of the band, are a gradient of their own</b> in a shape and in a
/// chart (FS-19 §4): Excel writes the colours between them as a bell in linear light. <b>So are three, the last
/// of which has the colour of the first</b>: a line from side to side has the other colour in its middle, wherever
/// its stop is, and a bell on either side; rectangles have it where its stop is, and mix as light; and with its
/// stop at an end it is one bell. Those of every other gradient are straight lines from stop to stop.
/// </remarks>
internal sealed record BandedGradient(ImmutableArray<GradientBandStop> Stops, GradientBandLayout Layout, bool Straight = false)
{
    private GradientBandStop[]? _ordered;
    private double? _steepness;

    /// <summary>What <c>with</c> copies: the gradient, and nothing that was worked out from it.</summary>
    private BandedGradient(BandedGradient other)
    {
        Stops = other.Stops;
        Layout = other.Layout;
        Straight = other.Straight;
    }

    /// <summary>The stops in FS-01 <b>OPEN-29 (g)</b>'s order, put into it once however often they are read.</summary>
    internal GradientBandStop[] Ordered => _ordered ??= GradientBands.Ordered(Stops);

    /// <summary>
    /// How far a channel of the colour would move from one end of the band to the other if it moved
    /// everywhere as fast as where it moves fastest: what decides how many bands the gradient needs.
    /// </summary>
    internal double Steepness => _steepness ??= GradientBands.SteepnessOf(this);

    /// <summary>Whether something shows through a part of it.</summary>
    internal bool Translucent => Ordered.Any(static stop => !stop.Color.IsOpaque);
}

/// <summary>
/// One band of a gradient: the part of the target inside it, the part it is painted over, and its
/// one colour.
/// </summary>
/// <param name="Polygons">
/// The target's polygons clipped to the band, in the frame the target was given in — where the
/// band's colour shows once every band is painted. Empty where the band reaches no part of the target
/// with an area — a band <c>ShapeFramePainter</c> drops.
/// </param>
/// <param name="Painted">
/// The target's polygons clipped to what the band is painted over: the band itself and, where the
/// band after it is opaque, that band too, so that the edge the two share lies over this band's ink
/// when the next is painted (see <see cref="GradientBands"/>' remarks). The same polygons as
/// <paramref name="Polygons"/> for the last band and for one followed by a translucent band, and
/// empty wherever <paramref name="Polygons"/> is.
/// </param>
/// <param name="Color">The band's colour: the stops interpolated at the band's centre position.</param>
internal readonly record struct GradientBand(
    ImmutableArray<ImmutableArray<(double X, double Y)>> Polygons,
    ImmutableArray<ImmutableArray<(double X, double Y)>> Painted,
    Rgba Color)
{
    /// <summary>Whether the band reaches no part of the target.</summary>
    internal bool IsEmpty => Polygons.IsDefaultOrEmpty;
}

/// <summary>
/// The banding helper of shapes (FS-19 §4), cells (FS-01 §6.5) and charts (FS-05 §7): a gradient turned
/// into bands of flat colour, each clipped to a target outline producer-side, because the IR has no
/// gradient (FS-08 §3.2) and its only clip is an axis-aligned <c>clipRect</c> (FS-08 §3.1).
/// </summary>
/// <remarks>
/// <para>
/// <b>One helper, three fronts.</b> Nothing here knows what a shape is: the caller hands over the stops,
/// the layout, the rectangle the gradient is laid over and the target polygons, all in one frame, and
/// gets the bands back in that frame. A chart's caller is in Rendlio.Charts, which compiles this file too. A
/// shape's is <c>ShapeFramePainter</c>, which decides
/// the frame from <c>@rotWithShape</c> and the rectangle from <c>a:tileRect</c>; a cell's is
/// <c>CellFillLayer</c>, which passes the cell, or the merged range, and the part of it that the
/// page shows.
/// </para>
/// <para>
/// <b>Linear: strips across the gradient vector.</b> ECMA-376 Part 1 §20.1.8.41 defines
/// <c>@ang</c>: "let its value be x measured clockwise. Then ( -sin x, cos x ) is a vector parallel
/// to the line of constant color in the gradient fill." The colour therefore changes along
/// <c>(cos x, sin x)</c>, which with the page's <c>+y</c> pointing down (FS-00 §6) points right at 0°
/// and down at 90°: 0° bands are vertical strips and 90° bands horizontal ones. <c>@scaled</c> stretches
/// the whole field with the rectangle, so that at 45° the line of constant colour is the rectangle's own
/// diagonal: read out of Excel's PDF (FS-19 §4). The colour band runs between the two
/// lines of constant colour through the rectangle's extreme corners, which is §20.1.8.33's "a
/// gradient fill encompasses the entire bounding box of the shape", and is cut into
/// <c>count</c> equal widths.
/// </para>
/// <para>
/// <b>Concentric: the focus, then rectangles out to the edge.</b> §20.1.8.31 states the focus of an
/// <c>a:path</c> gradient — "the "focus" rectangle for the center shade … The center shade fills the
/// entire tile except the margins specified by each attribute" — and §20.1.10.38's three path types
/// state a contour by name only. So the first band is the focus itself in the first stop's colour,
/// and the other <c>count − 1</c> are the rings between rectangles interpolated edge by edge from the
/// focus to the rectangle; position 0 sits at the focus, which is SpreadsheetML's own statement for
/// the sibling construct (§18.8.24: "the inner rectangle (color 1)"). In a shape the focus is a point,
/// which FS-19 <b>OPEN-39 (c)</b> measured.
/// </para>
/// <para>
/// <b>The bands partition the plane, and the end bands are unbounded.</b> A strip's two boundary
/// lines are shared exactly with its neighbours — one boundary value, used once with each sign — so
/// the bands neither overlap nor leave a gap, and their clipped areas sum to the target's. The first
/// and last strips, and the outermost ring, run on to infinity: ink outside the rectangle takes the end
/// colour rather than none.
/// </para>
/// <para>
/// <b>A band is painted over the next one too, because abutting bands show the page between
/// them.</b> A renderer that antialiases each fill on its own — FS-07 §11's, and MuPDF's over the PDF
/// — composites the second of two bands over a pixel the first covered only partly wherever their
/// shared edge falls inside the pixel, so up to a quarter of the page shows there: a light hairline
/// at every band edge, at every resolution except the few that put each edge on a pixel boundary.
/// So <see cref="GradientBand.Painted"/> is the band and the band after it, and the next band,
/// painted later, lands on a pixel already covered: the edge the two share is one antialiased edge
/// over ink, exactly so wherever a band is at least as wide along the gradient as a pixel. The overlap
/// stops at one band because the outline's own antialiased edge is composited once per band painted
/// along it: at most twice at any point this way, where bands each painted on to the end of the
/// gradient would be up to 64 times and would turn a curved outline's edge into a staircase. Only where the
/// bands are narrower than a pixel is it more (<see cref="OverFor"/>), as many as lie within one. A band
/// followed by a translucent one is not painted under it, because it would show through; those two
/// still abut. Where a ring ends at the gradient's rectangle and an opaque outermost band has ink beyond
/// it, the ring is painted <see cref="Seam"/> further, and the
/// outermost band, painted last, covers that. The partition stays in <see cref="GradientBand.Polygons"/>, which is what a band's
/// presence and its area are read from.
/// </para>
/// <para>
/// <b>Colour: per channel in sRGB, alpha included.</b> A band's colour is the stops interpolated at
/// the band's centre — <see cref="ColourAt"/>, with FS-01 <b>OPEN-29 (g)</b>'s ordering and
/// surrounding-stop rule and <b>(j)</b>'s rounding half away from zero, through
/// <see cref="GradientFills.Interpolate"/> for the three colour channels and the same expression for
/// the alpha. A cell's stops are opaque, so its bands are too.
/// </para>
/// <para>
/// Pure and deterministic: every angle through <see cref="DegreeTrig"/> (FS-19 §2.3 rule 8), a stated
/// count and no search (FS-00 §3 R4).
/// </para>
/// </remarks>
internal static class GradientBands
{
    /// <summary>
    /// The most bands a gradient is ever cut into. Excel writes the gradient of a cell as strips of its own,
    /// and never more of them than this (FS-01 §6.5, measured).
    /// </summary>
    internal const int MaxCount = 128;

    /// <summary>
    /// How many bands the gradient of a shape is cut into. The count is chosen, not Excel's, which writes a
    /// smooth shading there: at 64 a band of a shape 100 pt high is two pixels at 96 dots per inch, and the
    /// committed gradient's likeness to Excel's page goes from 0.960 with 32 to 0.974 (128 gives 0.976).
    /// </summary>
    internal const int ShapeCount = 64;

    /// <summary>How much a channel may change from one band to the next where the bands are as many as wished: Excel's own step.</summary>
    private const double FineStep = 2.0;

    /// <summary>The narrowest band worth drawing, in points: the narrowest strip of Excel's.</summary>
    private const double FineWidthPt = 0.24;

    /// <summary>
    /// The narrowest band of a gradient that is not opaque: three pixels at 96 dots per inch. No band of it can lie
    /// under the next one, so that a viewer lets a little of the page through at each edge, and fewer edges are
    /// fewer of those lines.
    /// </summary>
    private const double TranslucentWidthPt = 2.25;

    /// <summary>The change from which an eye finds the edge between two bands.</summary>
    private const double VisibleStep = 8.0;

    /// <summary>A pixel at 96 dots per inch: a band no wider than this shows no step, however much its colour changes.</summary>
    private const double PixelPt = 0.75;

    /// <summary>
    /// How far a side of the many-sided figure that stands for a circle may lie from the circle, in points:
    /// an eighth of a pixel at 96 dots per inch.
    /// </summary>
    private const double CircleTolerancePt = 0.1;

    /// <summary>
    /// How far a ring is painted past the gradient's own rectangle, under the outermost band: 0.75 pt, a
    /// pixel at 96 dots per inch, so that no pixel holds the edge of both. It is no more than that because
    /// the outline's own antialiased edge is composited once per ring along it.
    /// </summary>
    private const double Seam = 0.75;

    /// <summary>Cuts a gradient into bands and clips the target to each.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="rectangle">
    /// The rectangle the gradient is laid over — the shape's box, or its tile — in the target's frame.
    /// </param>
    /// <param name="target">
    /// The polygons to fill — closed, flattened, in the target's frame, each read under the nonzero
    /// rule with the others (FS-19 <b>OPEN-32</b>).
    /// </param>
    /// <param name="count">How many bands: 1 to <see cref="MaxCount"/>.</param>
    /// <param name="over">
    /// Over how many of the bands after it a band is painted too: one, or as many as <see cref="OverFor"/>
    /// says where the bands may be narrower than a pixel.
    /// </param>
    /// <returns>
    /// Exactly <paramref name="count"/> bands in paint order — position ascending, from the colour
    /// band's beginning to its end — each with the target's polygons inside it and the polygons it is
    /// painted over.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="gradient"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="count"/> is outside <c>1..</c><see cref="MaxCount"/>, the rectangle is not
    /// finite or has a negative side, or a stop's position is outside <c>[0, 1]</c>.
    /// </exception>
    /// <exception cref="ArgumentException">The gradient has no stop.</exception>
    /// <remarks>A single band is the whole plane at position 0.5.</remarks>
    internal static ImmutableArray<GradientBand> Band(
        BandedGradient gradient,
        IrRect rectangle,
        ImmutableArray<ImmutableArray<(double X, double Y)>> target,
        int count,
        int over = 1)
    {
        ArgumentNullException.ThrowIfNull(gradient);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(over, 1);

        if (!double.IsFinite(rectangle.X) || !double.IsFinite(rectangle.Y)
            || !double.IsFinite(rectangle.W) || !double.IsFinite(rectangle.H)
            || rectangle.W < 0.0 || rectangle.H < 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rectangle),
                rectangle,
                "The rectangle a gradient is laid over is finite and has no negative side.");
        }

        // Asked before anything is cut, so that a gradient without a stop is refused at once.
        _ = gradient.Ordered;

        Cut cut = gradient.Layout switch
        {
            GradientBandLayout.Linear linear => new StripCut(linear, rectangle, count),
            GradientBandLayout.Concentric concentric => new RingCut(concentric, rectangle, count),
            GradientBandLayout.Circular => new DiscCut(rectangle, count),
            _ => throw new ArgumentOutOfRangeException(
                nameof(gradient),
                gradient.Layout,
                "FS-19 §4 bands an a:lin or an a:path, and FS-01 §6.5 a linear or a path gradient."),
        };

        var colours = new Rgba[count];
        for (int k = 0; k < count; k++)
        {
            colours[k] = Sample(gradient, cut.Position(k));
        }

        ImmutableArray<GradientBand>.Builder bands = ImmutableArray.CreateBuilder<GradientBand>(count);
        for (int k = 0; k < count; k++)
        {
            ImmutableArray<ImmutableArray<(double X, double Y)>> shows = cut.Clip(target, k, k + 1);

            // Painted on over the bands after it as long as they are opaque and so cover what they are
            // painted over; under a translucent one this band would show through, and a band that
            // shows nowhere is painted nowhere.
            int end = k + 1;
            while (end < count && end - k <= over && colours[end].A == byte.MaxValue)
            {
                end++;
            }

            ImmutableArray<ImmutableArray<(double X, double Y)>> painted = shows.IsEmpty || end == k + 1
                ? shows
                : cut.Clip(target, k, end, seam: colours[count - 1].A == byte.MaxValue);

            bands.Add(new GradientBand(shows, painted, colours[k]));
        }

        return bands.MoveToImmutable();
    }

    /// <summary>
    /// The gradient's colour at one position along its colour band: FS-01 §6.5's "per-channel sRGB
    /// interpolation between stops", alpha included.
    /// </summary>
    /// <param name="stops">The stops, in any order.</param>
    /// <param name="position">The position, in <c>[0, 1]</c>.</param>
    /// <returns>The colour.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stops"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside <c>[0, 1]</c>.</exception>
    /// <remarks>
    /// FS-01 <b>OPEN-29 (g)</b>'s reading, generalised from 0.5 to any position: the stops are taken
    /// in ascending position with ties in the order given (a stable sort), the upper stop is the
    /// first at or above the position and the lower the last strictly below it. So a stop sitting on
    /// the position is the answer outright, two stops at one position are a hard edge rather than a
    /// division by zero, and a position outside every stop takes the nearest end stop's colour.
    /// </remarks>
    internal static Rgba ColourAt(IReadOnlyList<GradientBandStop> stops, double position)
    {
        ArgumentNullException.ThrowIfNull(stops);
        ArgumentOutOfRangeException.ThrowIfLessThan(position, 0.0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, 1.0);

        return Sample(new BandedGradient([.. stops], new GradientBandLayout.Linear(0.0, Scaled: false)), position);
    }

    /// <summary>How many bands a gradient is worth over a rectangle.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="rectangle">The rectangle it is laid over, in points on the page.</param>
    /// <returns>
    /// <c>Wanted</c>: as many as Excel would draw, a colour's own step of two and never narrower than its
    /// narrowest strip. <c>Enough</c>: from how many on the steps between them are not seen, because each is
    /// small or no wider than a pixel. Both are 1 to <see cref="MaxCount"/>, and the second is not above the first.
    /// </returns>
    internal static (int Wanted, int Enough) CountFor(BandedGradient gradient, IrRect rectangle)
    {
        ArgumentNullException.ThrowIfNull(gradient);

        double extent = ExtentPt(gradient.Layout, rectangle);
        int wanted = Whole(Math.Min(gradient.Steepness / FineStep, extent / (gradient.Translucent ? TranslucentWidthPt : FineWidthPt)));
        return (wanted, Math.Min(wanted, Whole(Math.Min(gradient.Steepness / VisibleStep, extent / PixelPt))));

        static int Whole(double bands) => bands >= MaxCount ? MaxCount : bands > 1.0 ? (int)Math.Ceiling(bands) : 1;
    }

    /// <summary>
    /// Over how many of the bands after it a band has to be painted, so that the page shows nowhere between
    /// them however narrow they are.
    /// </summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="rectangle">The rectangle it is laid over, in points on the page.</param>
    /// <param name="count">How many bands.</param>
    /// <returns>As many as lie within a pixel at 96 dots per inch, and one at least.</returns>
    /// <remarks>
    /// Where a pixel holds several bands, each of them covers only a part of it. What was painted there before
    /// the first of them has to be one whole band, or the paper shows through all of them.
    /// </remarks>
    internal static int OverFor(BandedGradient gradient, IrRect rectangle, int count)
    {
        ArgumentNullException.ThrowIfNull(gradient);

        double narrowest = ExtentPt(gradient.Layout, rectangle);
        if (gradient.Layout is GradientBandLayout.Concentric { Focus: var focus })
        {
            // Each side has a way of its own; one that the focus touches has none and no bands.
            foreach (double way in (ReadOnlySpan<double>)[
                rectangle.W * focus.Left, rectangle.H * focus.Top, rectangle.W * focus.Right, rectangle.H * focus.Bottom])
            {
                narrowest = Math.Abs(way) > 0.0 ? Math.Min(narrowest, Math.Abs(way)) : narrowest;
            }
        }

        double bands = PixelPt * count / narrowest;
        return bands < count ? Math.Max(1, (int)Math.Ceiling(bands)) : count;
    }

    /// <summary>
    /// What one band costs: how many corners are held against how many edges to cut it out, and above that how
    /// many corners it may itself have, each of which is written and held in memory.
    /// </summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="rectangle">The rectangle it is laid over, in points.</param>
    /// <param name="corners">How many corners the outline has that is filled.</param>
    /// <returns>A count, for a caller that has many gradients or a long outline.</returns>
    internal static long WorkFor(BandedGradient gradient, IrRect rectangle, long corners)
    {
        ArgumentNullException.ThrowIfNull(gradient);

        switch (gradient.Layout)
        {
            // One piece of two edges.
            case GradientBandLayout.Linear:
                return CornerWork * Math.Max(1, corners);

            // Four pieces of four edges.
            case GradientBandLayout.Concentric:
                return 4 * CornerWork * Math.Max(1, corners);

            // Two circles, and the outline takes on their corners as it is cut.
            default:
                long sides = SidesOf(RadiusOf(rectangle));
                return 2 * sides * (Math.Max(1, corners) + sides);
        }
    }

    /// <summary>What a corner costs that is written, in corners that are held against an edge.</summary>
    private const long CornerWork = 24;

    /// <summary>How many sides the figure has that stands for a circle.</summary>
    /// <remarks>
    /// A side of a figure of n sides round a circle of radius r stands r (1 / cos (π/n) − 1) off it, about
    /// r π² / 2n².
    /// </remarks>
    private static int SidesOf(double radius)
    {
        double wanted = Math.PI * Math.Sqrt(radius / (2.0 * CircleTolerancePt));
        return wanted >= MostSides ? MostSides : Math.Max(8, (int)Math.Ceiling(wanted));
    }

    private const int MostSides = 180;

    /// <summary>How long the way is from the gradient's beginning to its end, in the rectangle's own unit.</summary>
    private static double ExtentPt(GradientBandLayout layout, IrRect rectangle)
    {
        switch (layout)
        {
            case GradientBandLayout.Linear linear:
                (double dx, double dy) = VectorOf(linear, rectangle);
                double length = Math.Sqrt((dx * dx) + (dy * dy));
                return length > 0.0 ? ((Math.Abs(dx) * rectangle.W) + (Math.Abs(dy) * rectangle.H)) / length : 0.0;

            case GradientBandLayout.Concentric { Focus: var focus }:
                return Math.Max(
                    rectangle.W * Math.Max(Math.Abs(focus.Left), Math.Abs(focus.Right)),
                    rectangle.H * Math.Max(Math.Abs(focus.Top), Math.Abs(focus.Bottom)));

            case GradientBandLayout.Circular:
                return RadiusOf(rectangle);

            default:
                return 0.0;
        }
    }

    /// <summary>
    /// The way the colour changes along: <c>(cos x, sin x)</c>, or with <c>@scaled</c> what becomes of it when
    /// the whole field is stretched with the rectangle.
    /// </summary>
    /// <remarks>
    /// Measured: it is the line of constant colour that becomes (−w sin x, h cos x), and the vector stands at
    /// right angles to it. A rectangle with no extent on the axis the vector needs has no scaled vector to
    /// give; the unscaled one is kept, and the rectangle's zero extent then leaves every band empty.
    /// </remarks>
    private static (double Dx, double Dy) VectorOf(GradientBandLayout.Linear linear, IrRect rectangle)
    {
        // §20.1.8.41: the colour changes along (cos x, sin x), at right angles to the line of constant
        // colour (−sin x, cos x) the section states.
        double cos = DegreeTrig.Cos(linear.Angle);
        double sin = DegreeTrig.Sin(linear.Angle);
        if (linear.Scaled)
        {
            double sx = rectangle.H * cos;
            double sy = rectangle.W * sin;
            if (sx != 0.0 || sy != 0.0)
            {
                return (sx, sy);
            }
        }

        return (cos, sin);
    }

    /// <summary>How far the corners of the rectangle are from its middle.</summary>
    private static double RadiusOf(IrRect rectangle) =>
        Math.Sqrt((rectangle.W * rectangle.W) + (rectangle.H * rectangle.H)) / 2.0;

    /// <summary><see cref="BandedGradient.Steepness"/>, read off <see cref="MaxCount"/> equal steps.</summary>
    internal static double SteepnessOf(BandedGradient gradient)
    {
        int most = 0;
        Rgba before = Sample(gradient, 0.0);
        for (int step = 1; step <= MaxCount; step++)
        {
            Rgba here = Sample(gradient, (double)step / MaxCount);
            most = Math.Max(most, Math.Max(
                Math.Max(Math.Abs(here.R - before.R), Math.Abs(here.G - before.G)),
                Math.Max(Math.Abs(here.B - before.B), Math.Abs(here.A - before.A))));
            before = here;
        }

        return (double)most * MaxCount;
    }

    /// <summary><see cref="ColourAt"/> at every step of the way from the first colour to the last.</summary>
    /// <param name="stops">The stops, in any order.</param>
    /// <param name="steps">How many steps the way has.</param>
    /// <returns>One colour more than steps.</returns>
    internal static Rgba[] Ramp(ImmutableArray<GradientBandStop> stops, int steps)
    {
        GradientBandStop[] ordered = Ordered(stops);
        return [.. Enumerable.Range(0, steps + 1).Select(step => Sample(ordered, (double)step / steps))];
    }

    /// <summary>
    /// The stops in FS-01 <b>OPEN-29 (g)</b>'s order — ascending position, ties as given — after the
    /// argument checks the public entry points promise.
    /// </summary>
    internal static GradientBandStop[] Ordered(ImmutableArray<GradientBandStop> stops)
    {
        if (stops.IsDefaultOrEmpty)
        {
            throw new ArgumentException(
                "A gradient with no usable stop names no colour; its caller paints nothing rather than banding it (FS-01 OPEN-29 (f)).",
                nameof(stops));
        }

        foreach (GradientBandStop stop in stops)
        {
            if (!(stop.Position >= 0.0 && stop.Position <= 1.0))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(stops),
                    stop.Position,
                    "A stop's position is on the colour band, in [0, 1]; the caller drops one that is not (FS-01 OPEN-29 (e)).");
            }
        }

        // OrderBy is a stable sort, so equal positions keep the order given — the property that
        // makes two stops at one position a hard edge in the order the file wrote them.
        return [.. stops.OrderBy(static stop => stop.Position)];
    }

    /// <summary>The colour at one position of a gradient.</summary>
    private static Rgba Sample(BandedGradient gradient, double position)
    {
        GradientBandStop[] stops = gradient.Ordered;
        if (!gradient.Straight
            && stops is [{ Position: 0.0, Color.IsOpaque: true } first, .., { Position: 1.0, Color.IsOpaque: true } last])
        {
            switch (stops.Length, gradient.Layout)
            {
                case (2, _):
                    return DrawingMlColorTransforms.Bell(first.Color, last.Color, position);

                // One way alone.
                case (3, _) when stops[1].Position is 0.0 && There(stops[1]):
                    return DrawingMlColorTransforms.Bell(stops[1].Color, last.Color, position);

                case (3, _) when stops[1].Position is 1.0 && There(stops[1]):
                    return DrawingMlColorTransforms.Bell(first.Color, stops[1].Color, position);

                case (3, GradientBandLayout.Linear) when There(stops[1]):
                    return position <= 0.5
                        ? DrawingMlColorTransforms.Bell(first.Color, stops[1].Color, position * 2.0)
                        : DrawingMlColorTransforms.Bell(stops[1].Color, last.Color, (position * 2.0) - 1.0);

                case (3, GradientBandLayout.Concentric) when There(stops[1]):
                    double at = stops[1].Position;
                    return DrawingMlColorTransforms.MixedAsLight(
                        first.Color, stops[1].Color, position <= at ? position / at : (1.0 - position) / (1.0 - at));
            }

            // There and back again.
            bool There(GradientBandStop middle) =>
                first.Color == last.Color && middle.Color.IsOpaque;
        }

        if (position <= stops[0].Position)
        {
            return stops[0].Color;
        }

        // Found by halving, because every band of every cell asks and a file may state any number of stops.
        int under = 0;
        int upper = stops.Length;
        while (upper - under > 1)
        {
            int middle = under + ((upper - under) / 2);
            if (stops[middle].Position >= position)
            {
                upper = middle;
            }
            else
            {
                under = middle;
            }
        }

        if (upper == stops.Length)
        {
            return stops[^1].Color;
        }

        // `upper` is the FIRST stop at or above the position and the first stop is strictly below
        // it, so the one before `upper` is strictly below too and the span is strictly positive.
        GradientBandStop below = stops[upper - 1];
        GradientBandStop above = stops[upper];
        double fraction = (position - below.Position) / (above.Position - below.Position);

        return Interpolate(below.Color, above.Color, fraction);
    }

    /// <summary>
    /// <see cref="GradientFills.Interpolate"/> on the three colour channels, and the same expression
    /// on the alpha — which that primitive forces opaque, because a cell colour has no alpha to keep.
    /// </summary>
    private static Rgba Interpolate(Rgba from, Rgba to, double fraction)
    {
        Rgba colour = GradientFills.Interpolate(from, to, fraction);
        byte alpha = (byte)Math.Round(from.A + ((to.A - from.A) * fraction), MidpointRounding.AwayFromZero);

        return new Rgba((colour.Value & 0xFFFF_FF00u) | alpha);
    }

    /// <summary>
    /// <paramref name="outer"/> less <paramref name="inner"/>, which lies inside it: at most four
    /// rectangles — the slabs above and below the inner one, and the two beside it.
    /// </summary>
    private static ImmutableArray<ImmutableArray<HalfPlane>> Difference(Box outer, Box inner)
    {
        if (outer.IsEmpty)
        {
            return [];
        }

        if (inner.IsEmpty)
        {
            return [outer.Planes()];
        }

        ImmutableArray<ImmutableArray<HalfPlane>>.Builder pieces =
            ImmutableArray.CreateBuilder<ImmutableArray<HalfPlane>>(4);

        Box[] slabs =
        [
            new(outer.Left, outer.Top, outer.Right, inner.Top),
            new(outer.Left, inner.Bottom, outer.Right, outer.Bottom),
            new(outer.Left, inner.Top, inner.Left, inner.Bottom),
            new(inner.Right, inner.Top, outer.Right, inner.Bottom),
        ];

        foreach (Box slab in slabs)
        {
            if (!slab.IsEmpty)
            {
                pieces.Add(slab.Planes());
            }
        }

        return pieces.ToImmutable();
    }

    /// <summary>
    /// The whole plane less <paramref name="inner"/>: the two half-planes above and below it, and the
    /// two half-strips beside it — or the whole plane, where <paramref name="inner"/> is empty.
    /// </summary>
    private static ImmutableArray<ImmutableArray<HalfPlane>> Complement(Box inner)
    {
        if (inner.IsEmpty)
        {
            return [[]];
        }

        return
        [
            [Box.Above(inner.Top)],
            [Box.Below(inner.Bottom)],
            [Box.LeftOf(inner.Left), Box.Below(inner.Top), Box.Above(inner.Bottom)],
            [Box.RightOf(inner.Right), Box.Below(inner.Top), Box.Above(inner.Bottom)],
        ];
    }

    /// <summary>Every target polygon clipped to every piece of one band's region.</summary>
    private static ImmutableArray<ImmutableArray<(double X, double Y)>> Clipped(
        ImmutableArray<ImmutableArray<(double X, double Y)>> target,
        ImmutableArray<ImmutableArray<HalfPlane>> pieces)
    {
        if (target.IsDefaultOrEmpty || pieces.IsDefaultOrEmpty)
        {
            return [];
        }

        ImmutableArray<ImmutableArray<(double X, double Y)>>.Builder clipped =
            ImmutableArray.CreateBuilder<ImmutableArray<(double X, double Y)>>();

        foreach (ImmutableArray<HalfPlane> piece in pieces)
        {
            foreach (ImmutableArray<(double X, double Y)> polygon in target)
            {
                ImmutableArray<(double X, double Y)> kept = PolygonClip.Clip(polygon, piece);
                if (!kept.IsEmpty)
                {
                    clipped.Add(kept);
                }
            }
        }

        return clipped.ToImmutable();
    }

    /// <summary>
    /// The gradient vector of an <c>a:lin</c> over a rectangle, and where the colour band begins and how long it is, as
    /// projections onto that vector.
    /// </summary>
    /// <param name="linear">The gradient's angle.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <returns>The vector, the band's beginning and its length, which is 0 where the rectangle has none.</returns>
    internal static (double Dx, double Dy, double First, double Span) Along(GradientBandLayout.Linear linear, IrRect rectangle)
    {
        double cos = DegreeTrig.Cos(linear.Angle);
        double sin = DegreeTrig.Sin(linear.Angle);

        // §20.1.8.41: the colour changes along (cos x, sin x), at right angles to the line of
        // constant colour (−sin x, cos x) the section states.
        (double dx, double dy) = (cos, sin);
        if (linear.Scaled)
        {
            // Measured: the whole field is stretched with the rectangle, so it is the line of constant
            // colour that becomes (−w sin x, h cos x), and the vector stands at right angles to it. A
            // rectangle with no extent on the axis the vector needs has no scaled vector to give; the
            // unscaled one is kept, and the rectangle's zero extent then leaves every band empty,
            // which is what it bounds.
            double sx = rectangle.H * cos;
            double sy = rectangle.W * sin;
            if (sx != 0.0 || sy != 0.0)
            {
                (dx, dy) = (sx, sy);
            }
        }

        // The colour band runs between the lines of constant colour through the rectangle's two
        // extreme corners. Positions along it are projections onto the vector, which needs no
        // normalising: a common factor scales every projection and every boundary alike.
        double first = double.PositiveInfinity;
        double last = double.NegativeInfinity;
        foreach ((double x, double y) in Corners(rectangle))
        {
            double along = (dx * x) + (dy * y);
            first = Math.Min(first, along);
            last = Math.Max(last, along);
        }

        return (dx, dy, first, last - first);
    }

    /// <summary>A rectangle's four corners.</summary>
    private static (double X, double Y)[] Corners(IrRect rectangle) =>
    [
        (rectangle.X, rectangle.Y),
        (rectangle.X + rectangle.W, rectangle.Y),
        (rectangle.X + rectangle.W, rectangle.Y + rectangle.H),
        (rectangle.X, rectangle.Y + rectangle.H),
    ];

    /// <summary>
    /// A layout cut into bands: where along the colour band each band's colour is taken, and the
    /// region between two of the boundaries the bands are cut at.
    /// </summary>
    /// <remarks>
    /// Band <c>k</c>'s first boundary is the one it shares with band <c>k − 1</c>, and band 0 has none.
    /// So band <c>k</c> is <c>Between(k, k + 1)</c>, a band painted on over the next one is
    /// <c>Between(k, k + 2)</c>, and a region reaching past the last band is unbounded there — the
    /// end bands'. A region is returned as the convex pieces it is the union
    /// of, each the half-planes it is the intersection of: no piece is no region, and one piece with
    /// no half-plane is the whole plane.
    /// </remarks>
    private abstract class Cut
    {
        /// <summary>Where along the colour band band <paramref name="band"/>'s colour is taken.</summary>
        internal abstract double Position(int band);

        /// <summary>
        /// The region from band <paramref name="from"/>'s first boundary to band
        /// <paramref name="to"/>'s — the bands <paramref name="from"/> to <paramref name="to"/> − 1.
        /// </summary>
        /// <param name="from">The first band of the region.</param>
        /// <param name="to">The band after its last.</param>
        /// <param name="seam">
        /// Whether a boundary that lies on the gradient's rectangle is moved out by <see cref="Seam"/>.
        /// </param>
        /// <returns>The region.</returns>
        internal abstract ImmutableArray<ImmutableArray<HalfPlane>> Between(int from, int to, bool seam = false);

        /// <summary>The target's polygons inside that region.</summary>
        internal virtual ImmutableArray<ImmutableArray<(double X, double Y)>> Clip(
            ImmutableArray<ImmutableArray<(double X, double Y)>> target, int from, int to, bool seam = false) =>
            Clipped(target, Between(from, to, seam));
    }

    /// <summary>
    /// §20.1.8.41's strips: <c>count</c> equal widths of the colour band, each the region between two
    /// lines of constant colour.
    /// </summary>
    private sealed class StripCut : Cut
    {
        private readonly int _count;
        private readonly double _dx;
        private readonly double _dy;

        /// <summary>
        /// Each band's first boundary, as a projection onto the gradient vector (index 0 unused), or
        /// <see langword="null"/> where the rectangle has no extent along the vector.
        /// </summary>
        private readonly double[]? _boundaries;

        internal StripCut(GradientBandLayout.Linear linear, IrRect rectangle, int count)
        {
            _count = count;
            (_dx, _dy, double first, double span) = Along(linear, rectangle);
            if (!(span > 0.0) || !double.IsFinite(span))
            {
                // No extent along the vector: a rectangle of zero width under a 0° vector, or one
                // with no area at all. Nothing such a rectangle bounds has an area, so there is no
                // ink to band.
                return;
            }

            // One value per boundary, used once with each sign — so the two strips that share a line
            // cut every edge that crosses it at the same point (see HalfPlane's remarks).
            _boundaries = new double[count];
            for (int k = 1; k < count; k++)
            {
                _boundaries[k] = first + ((span * k) / count);
            }
        }

        internal override double Position(int band) => (band + 0.5) / _count;

        internal override ImmutableArray<ImmutableArray<HalfPlane>> Between(int from, int to, bool seam = false)
        {
            if (_boundaries is null)
            {
                return [];
            }

            ImmutableArray<HalfPlane>.Builder planes = ImmutableArray.CreateBuilder<HalfPlane>(2);

            // The first strip has no lower line and the last no upper one: ink beyond the rectangle
            // takes the end colours.
            if (from > 0)
            {
                planes.Add(new HalfPlane(_dx, _dy, _boundaries[from]));
            }

            if (to < _count)
            {
                planes.Add(new HalfPlane(-_dx, -_dy, -_boundaries[to]));
            }

            return [planes.ToImmutable()];
        }
    }

    /// <summary>
    /// The concentric construction: the focus, then the rings between rectangles interpolated edge by
    /// edge from the focus out to the gradient's rectangle, the last ring unbounded.
    /// </summary>
    private sealed class RingCut : Cut
    {
        private readonly int _count;

        /// <summary>
        /// Band <c>k</c>'s first boundary at <c>[k − 1]</c>: the rectangle at position
        /// <c>(k − 1) / (count − 1)</c>, clipped to the gradient's rectangle — the focus at 0.
        /// </summary>
        private readonly Box[] _nested;

        private readonly Box _rectangle;

        internal RingCut(GradientBandLayout.Concentric concentric, IrRect rectangle, int count)
        {
            _count = count;

            int rings = count - 1;
            _nested = new Box[rings];

            var outer = Box.Of(rectangle);
            _rectangle = outer;

            // §20.1.8.31: the focus is "specified relative to the fill tile rectangle". An edge that is
            // not a finite number states no focus; the rectangle's own centre point is taken, which is
            // the one rectangle every finite inset set collapses towards.
            Box focus = concentric.Focus.Of(rectangle) is IrRect stated
                ? Box.Of(stated)
                : new Box(outer.CentreX, outer.CentreY, outer.CentreX, outer.CentreY);

            // Each edge moves monotonically in i — an edge moving inward stays outside the rectangle
            // until it reaches it — so the clipped rectangles are nested, and a ring is one minus the
            // one inside it.
            for (int i = 0; i < rings; i++)
            {
                _nested[i] = Box.Lerp(focus, outer, (double)i / rings).Within(outer);
            }
        }

        /// <remarks>
        /// One band is the whole plane at the midpoint — the single-band case both layouts share.
        /// Otherwise the focus band is the centre shade, at the colour band's beginning, and each ring
        /// is taken at its own centre.
        /// </remarks>
        internal override double Position(int band) =>
            _count == 1 ? 0.5 : band == 0 ? 0.0 : (band - 0.5) / (_count - 1);

        internal override ImmutableArray<ImmutableArray<HalfPlane>> Between(int from, int to, bool seam = false)
        {
            // The focus band has no first boundary, and a region reaching past the outermost ring is
            // everything outside its inner rectangle — the rectangle's own margin and, past it,
            // whatever ink the target has beyond the rectangle.
            Box? inside = from == 0 ? null : _nested[from - 1];
            Box? around = to >= _count ? null : seam ? _nested[to - 1].Past(_rectangle, Seam) : _nested[to - 1];

            return (inside, around) switch
            {
                (Box inner, Box outer) => Difference(outer, inner),
                (Box inner, null) => Complement(inner),
                (null, Box outer) => outer.IsEmpty ? [] : [outer.Planes()],
                (null, null) => [[]],
            };
        }
    }

    /// <summary>
    /// The circles: <c>count</c> equal widths of the way from the middle of the rectangle to its corners, the last
    /// ring unbounded.
    /// </summary>
    /// <remarks>
    /// A ring is no union of a few convex pieces, so it is not returned as half-planes: it is what the target
    /// has inside the outer circle, with what it has inside the inner one wound the other way round, which the
    /// nonzero rule leaves out.
    /// </remarks>
    private sealed class DiscCut : Cut
    {
        private readonly int _count;
        private readonly double _x;
        private readonly double _y;
        private readonly double _radius;
        private readonly ImmutableArray<(double X, double Y)> _sides;

        internal DiscCut(IrRect rectangle, int count)
        {
            _count = count;
            (_x, _y) = (rectangle.X + (rectangle.W / 2.0), rectangle.Y + (rectangle.H / 2.0));
            _radius = RadiusOf(rectangle);

            int sides = SidesOf(_radius);
            ImmutableArray<(double X, double Y)>.Builder normals = ImmutableArray.CreateBuilder<(double X, double Y)>(sides);
            for (int side = 0; side < sides; side++)
            {
                double angle = 360.0 * DegreeTrig.UnitsPerDegree * side / sides;
                normals.Add((DegreeTrig.Cos(angle), DegreeTrig.Sin(angle)));
            }

            _sides = normals.MoveToImmutable();
        }

        internal override double Position(int band) => (band + 0.5) / _count;

        internal override ImmutableArray<ImmutableArray<HalfPlane>> Between(int from, int to, bool seam = false) =>
            throw new NotSupportedException("A ring between two circles is not a union of convex pieces; Clip answers for it.");

        internal override ImmutableArray<ImmutableArray<(double X, double Y)>> Clip(
            ImmutableArray<ImmutableArray<(double X, double Y)>> target, int from, int to, bool seam = false)
        {
            if (target.IsDefaultOrEmpty || !(_radius > 0.0) || !double.IsFinite(_radius))
            {
                return [];
            }

            ImmutableArray<ImmutableArray<(double X, double Y)>> outer = to >= _count ? target : Clipped(target, [Disc(to)]);
            if (from == 0)
            {
                return outer;
            }

            ImmutableArray<ImmutableArray<(double X, double Y)>> inner = Clipped(target, [Disc(from)]);
            double area = 0.0;
            foreach (ImmutableArray<(double X, double Y)> polygon in outer)
            {
                area += PolygonClip.SignedArea(polygon);
            }

            foreach (ImmutableArray<(double X, double Y)> polygon in inner)
            {
                area -= PolygonClip.SignedArea(polygon);
            }

            return Math.Abs(area) < PolygonClip.DegenerateAreaPt2
                ? []
                : [.. outer, .. inner.Select(static polygon => polygon.Reverse().ToImmutableArray())];
        }

        /// <summary>The many-sided figure round the circle at a band's first boundary.</summary>
        private ImmutableArray<HalfPlane> Disc(int boundary)
        {
            double radius = _radius * boundary / _count;
            return ImmutableArray.CreateRange(
                _sides,
                static (side, at) => new HalfPlane(-side.X, -side.Y, -(side.X * at.X) - (side.Y * at.Y) - at.Radius),
                (X: _x, Y: _y, Radius: radius));
        }
    }

    /// <summary>An axis-aligned rectangle by its four edges, which may cross — an empty one.</summary>
    private readonly record struct Box(double Left, double Top, double Right, double Bottom)
    {
        /// <summary>Whether the rectangle encloses no area.</summary>
        internal bool IsEmpty => !(Right > Left && Bottom > Top);

        /// <summary>The horizontal centre.</summary>
        internal double CentreX => (Left + Right) / 2.0;

        /// <summary>The vertical centre.</summary>
        internal double CentreY => (Top + Bottom) / 2.0;

        internal static Box Of(IrRect rectangle) =>
            new(rectangle.X, rectangle.Y, rectangle.X + rectangle.W, rectangle.Y + rectangle.H);

        /// <summary>Each edge interpolated from <paramref name="from"/> to <paramref name="to"/>.</summary>
        internal static Box Lerp(Box from, Box to, double t) => new(
            from.Left + ((to.Left - from.Left) * t),
            from.Top + ((to.Top - from.Top) * t),
            from.Right + ((to.Right - from.Right) * t),
            from.Bottom + ((to.Bottom - from.Bottom) * t));

        /// <summary>The part of this rectangle inside <paramref name="outer"/>.</summary>
        internal Box Within(Box outer) => new(
            Math.Max(Left, outer.Left),
            Math.Max(Top, outer.Top),
            Math.Min(Right, outer.Right),
            Math.Min(Bottom, outer.Bottom));

        /// <summary>This rectangle, each edge that lies on <paramref name="outer"/>'s moved out by <paramref name="by"/>.</summary>
        internal Box Past(Box outer, double by) => new(
            Left == outer.Left ? Left - by : Left,
            Top == outer.Top ? Top - by : Top,
            Right == outer.Right ? Right + by : Right,
            Bottom == outer.Bottom ? Bottom + by : Bottom);

        /// <summary>The four half-planes the rectangle is the intersection of.</summary>
        internal ImmutableArray<HalfPlane> Planes() =>
            [RightOf(Left), LeftOf(Right), Below(Top), Above(Bottom)];

        /// <summary><c>x ≥ x0</c>.</summary>
        internal static HalfPlane RightOf(double x0) => new(1.0, 0.0, x0);

        /// <summary><c>x ≤ x0</c>.</summary>
        internal static HalfPlane LeftOf(double x0) => new(-1.0, 0.0, -x0);

        /// <summary><c>y ≥ y0</c> — below the line, because <c>+y</c> points down the page.</summary>
        internal static HalfPlane Below(double y0) => new(0.0, 1.0, y0);

        /// <summary><c>y ≤ y0</c> — above the line.</summary>
        internal static HalfPlane Above(double y0) => new(0.0, -1.0, -y0);
    }
}
