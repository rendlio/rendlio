using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Ir;
// RE-1228's fixture author already owns a `ShapeTransform` in this namespace — the DTO that writes
// an `a:xfrm` into a generated workbook — so the engine type this suite is about has to be named
// through an alias rather than shadowed. Aliased here rather than renaming either side: the
// fixture DTO is another front's and the engine type is the name FS-19 §3's implementation carries.
using EngineTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §5's arrowhead geometry and its orientation: the provisional size table (OPEN-11), which
/// types are filled, and the end tangent a head is turned by.
/// </summary>
public sealed class ArrowheadGeometryTests
{
    private const double Width = 2.0;

    [Fact]
    public void FS_19_5s_provisional_table_is_the_one_this_type_implements()
    {
        // The FS text is the requirement, so the multiples live in FS-19 §5 and this suite holds
        // the implementation to the document rather than to a second copy of the numbers. Parsed
        // out of §5's own table, which is the only place they are stated.
        string section = Fs19LineSection();

        foreach ((string token, ArrowheadSize size) in ((string, ArrowheadSize)[])
            [("sm", ArrowheadSize.Small), ("med", ArrowheadSize.Medium), ("lg", ArrowheadSize.Large)])
        {
            double multiple = ArrowheadGeometry.WidthMultiple(size);
            string row = FormattableString.Invariant($"| `{token}` | {multiple:0} | {multiple:0} |");
            section.ShouldContain(
                row,
                Case.Sensitive,
                $"FS-19 §5's arrowhead-size table has to carry the row this type implements: {row}");
        }

        // Monotone and distinct, which is the property the geometry relies on: three sizes that
        // coincided would make @w and @len unobservable.
        ArrowheadGeometry.WidthMultiple(ArrowheadSize.Small)
            .ShouldBeLessThan(ArrowheadGeometry.WidthMultiple(ArrowheadSize.Medium));
        ArrowheadGeometry.WidthMultiple(ArrowheadSize.Medium)
            .ShouldBeLessThan(ArrowheadGeometry.WidthMultiple(ArrowheadSize.Large));
    }

    [Theory]
    [InlineData(nameof(ArrowheadType.Triangle), true)]
    [InlineData(nameof(ArrowheadType.Stealth), true)]
    [InlineData(nameof(ArrowheadType.Diamond), true)]
    [InlineData(nameof(ArrowheadType.Oval), true)]
    [InlineData(nameof(ArrowheadType.Arrow), false)]
    public void Four_of_the_five_heads_are_filled_and_arrow_is_stroked(string type, bool filled)
    {
        // FS-19 §5 rule 2 keys the line-end inset off this: a filled head insets the stroke, and a
        // stroked one is drawn over the line end. `arrow` is the only open one — a chevron with no
        // back edge — so it is the only one with a zero inset.
        Arrowhead head = ArrowheadGeometry.Build(
            Enum.Parse<ArrowheadType>(type),
            ArrowheadSize.Medium,
            ArrowheadSize.Medium,
            Width);

        head.Filled.ShouldBe(filled, type);
        head.Segments.ShouldNotBeEmpty(type);
        head.Segments[0].Cmd.ShouldBe('M');

        if (filled)
        {
            head.Segments[^1].Cmd.ShouldBe('Z', $"{type} is a region, so its outline closes");
            head.InsetPt.ShouldBeGreaterThan(0.0);
        }
        else
        {
            head.Segments.ShouldNotContain(static s => s.Cmd == 'Z', $"{type} is an open chevron");
            head.InsetPt.ShouldBe(0.0);
        }

        IrProbe.Validate(filled
                ? new IrFillPathOp([.. head.Segments], 0xFF000000u, ShapeOutline.FillRule)
                : new IrStrokePathOp([.. head.Segments], 0xFF000000u, Width))
            .Select(static error => error.ToString())
            .ShouldBeEmpty(type);
    }

    [Fact]
    public void Type_none_draws_nothing_and_insets_nothing()
    {
        Arrowhead head = ArrowheadGeometry.Build(
            ArrowheadType.None,
            ArrowheadSize.Large,
            ArrowheadSize.Large,
            Width);

        head.Segments.ShouldBeEmpty();
        head.InsetPt.ShouldBe(0.0);
        head.Filled.ShouldBeFalse();
    }

    [Fact]
    public void A_zero_or_non_finite_line_width_draws_nothing()
    {
        // A head sized in multiples of the width has no size at a zero width, and drawing it at
        // some minimum would be geometry no file asked for.
        foreach (double width in (double[])[0.0, -1.0, double.NaN, double.PositiveInfinity])
        {
            ArrowheadGeometry.Build(ArrowheadType.Triangle, ArrowheadSize.Medium, ArrowheadSize.Medium, width)
                .Segments.ShouldBeEmpty(width.ToString("R", CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void Every_head_has_its_tip_at_the_origin_with_its_body_behind_it()
    {
        // The frame contract: tip at (0, 0), +x the way the head points, so the body is at x ≤ 0.
        // A caller places a head by composing a rotation for the tangent with a translation, and
        // that only works if the frame is this one.
        foreach (ArrowheadType type in (ArrowheadType[])
            [ArrowheadType.Triangle, ArrowheadType.Stealth, ArrowheadType.Diamond, ArrowheadType.Oval, ArrowheadType.Arrow])
        {
            Arrowhead head = ArrowheadGeometry.Build(type, ArrowheadSize.Medium, ArrowheadSize.Medium, Width);

            PathBounds.TryMeasure(head.Segments, out IrRect bounds).ShouldBeTrue(type.ToString());
            (bounds.X + bounds.W).ShouldBe(0.0, 1e-12, $"{type}'s tip is the rightmost point");
            bounds.X.ShouldBeLessThan(0.0, $"{type}'s body is behind the tip");

            // And the tip is on the axis, not merely at the right edge.
            bounds.Y.ShouldBeLessThan(0.0);
            (bounds.Y + bounds.H).ShouldBeGreaterThan(0.0);
        }
    }

    [Fact]
    public void A_heads_size_is_the_stated_multiple_of_the_line_width()
    {
        // med/med at a 2 pt width is three widths each way: 6 pt long and 6 pt across.
        Arrowhead head = ArrowheadGeometry.Build(
            ArrowheadType.Triangle,
            ArrowheadSize.Medium,
            ArrowheadSize.Medium,
            Width);

        PathBounds.TryMeasure(head.Segments, out IrRect bounds).ShouldBeTrue();
        bounds.W.ShouldBe(6.0, 1e-12);
        bounds.H.ShouldBe(6.0, 1e-12);

        // And the two dimensions are independent, which is what makes @w and @len two attributes.
        Arrowhead stubby = ArrowheadGeometry.Build(
            ArrowheadType.Triangle,
            ArrowheadSize.Large,
            ArrowheadSize.Small,
            Width);

        PathBounds.TryMeasure(stubby.Segments, out IrRect stubbyBounds).ShouldBeTrue();
        stubbyBounds.W.ShouldBe(4.0, 1e-12, "len sm is two widths");
        stubbyBounds.H.ShouldBe(8.0, 1e-12, "w lg is four widths");
    }

    [Theory]
    [InlineData(0.0, 1.0, 0.0)]
    [InlineData(0.0, 0.0, 1.0)]
    [InlineData(45.0, 1.0, 1.0)]
    public void A_head_is_turned_by_the_paths_end_tangent(double degrees, double dx, double dy)
    {
        // FS-19 §5 rule 2: "the head's orientation is the path tangent at that end". A straight
        // line from the origin in the stated direction, and the frame's first column has to be the
        // unit tangent — which is what (cos, sin) of the tangent's angle is.
        double norm = Math.Sqrt((dx * dx) + (dy * dy));
        ImmutableArray<IrPathSeg> line =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('L', [dx * 10.0, dy * 10.0]),
        ];

        ArrowheadGeometry.TryFrameFor(line, atStart: false, out EngineTransform frame).ShouldBeTrue();

        frame.A.ShouldBe(dx / norm, 1e-12, FormattableString.Invariant($"cos at {degrees}°"));
        frame.B.ShouldBe(dy / norm, 1e-12, FormattableString.Invariant($"sin at {degrees}°"));
        frame.E.ShouldBe(dx * 10.0, 1e-12, "the frame sits at the path's end point");
        frame.F.ShouldBe(dy * 10.0, 1e-12);

        // The head-end frame is the same line read the other way, so it points back out of it.
        ArrowheadGeometry.TryFrameFor(line, atStart: true, out EngineTransform start).ShouldBeTrue();
        start.A.ShouldBe(-dx / norm, 1e-12);
        start.B.ShouldBe(-dy / norm, 1e-12);
        start.E.ShouldBe(0.0);
        start.F.ShouldBe(0.0);
    }

    [Fact]
    public void A_curves_tangent_is_its_last_control_leg()
    {
        // FS-19 §5 rule 2 through a C rather than an L. The cubic below leaves its end point
        // travelling from (10, 0) to (10, 10) — straight down — so the frame's tangent is (0, 1)
        // even though the chord from the start is diagonal. A frame taken from the chord would read
        // (0.707, 0.707) and this assertion separates the two.
        ImmutableArray<IrPathSeg> curve =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('C', [0.0, 0.0, 10.0, 0.0, 10.0, 10.0]),
        ];

        ArrowheadGeometry.TryFrameFor(curve, atStart: false, out EngineTransform frame).ShouldBeTrue();

        frame.A.ShouldBe(0.0, 1e-9, "the last leg is vertical");
        frame.B.ShouldBe(1.0, 1e-9);
        frame.E.ShouldBe(10.0, 1e-12);
        frame.F.ShouldBe(10.0, 1e-12);
    }

    [Fact]
    public void A_degenerate_last_leg_falls_back_to_the_previous_point()
    {
        // A cubic whose second control point coincides with its end has a zero last leg. The chord
        // from earlier in the segment is then the best statement of where it was going, and the
        // fallback walks backwards through as many coincident points as it meets.
        ImmutableArray<IrPathSeg> curve =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('C', [5.0, 0.0, 10.0, 0.0, 10.0, 0.0]),
        ];

        ArrowheadGeometry.TryFrameFor(curve, atStart: false, out EngineTransform frame).ShouldBeTrue();
        frame.A.ShouldBe(1.0, 1e-9, "the fallback reads the horizontal approach");
        frame.B.ShouldBe(0.0, 1e-9);
    }

    [Fact]
    public void A_path_with_no_tangent_has_no_frame()
    {
        // Fewer than two distinct points is no orientation to give a head, and FS-19 §5 rule 2
        // makes the tangent the orientation — so there is nothing to invent.
        ArrowheadGeometry.TryFrameFor([new IrPathSeg('M', [1.0, 2.0])], atStart: false, out _)
            .ShouldBeFalse("a bare moveTo");

        ArrowheadGeometry.TryFrameFor(
            [new IrPathSeg('M', [1.0, 2.0]), new IrPathSeg('L', [1.0, 2.0])],
            atStart: false,
            out _).ShouldBeFalse("a zero-length line");

        ArrowheadGeometry.TryFrameFor([], atStart: false, out _).ShouldBeFalse("an empty path");
    }

    /// <summary>FS-19 §5's text, from the heading to the next one.</summary>
    private static string Fs19LineSection()
    {
        string document = RepoPaths.Text("docs/FS/FS-19-drawing-shapes.md");
        int open = document.IndexOf("\n## 5. Lines", StringComparison.Ordinal);
        open.ShouldBeGreaterThan(0, "FS-19 §5 is where the arrowhead table lives");

        int close = document.IndexOf("\n## 6.", open, StringComparison.Ordinal);
        close.ShouldBeGreaterThan(open);

        return document[open..close];
    }
}
