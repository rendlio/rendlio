using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;
// RE-1228's fixture author already owns a `ShapeTransform` in this namespace — the DTO that writes
// an `a:xfrm` into a generated workbook — so the engine type this suite is about has to be named
// through an alias rather than shadowed. Aliased here rather than renaming either side: the
// fixture DTO is another front's and the engine type is the name FS-19 §3's implementation carries.
using EngineTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §5's arrowhead geometry and its orientation: §5.2's measured size and placement rules
/// (OPEN-11, resolved), which types are filled, and the end tangent a head is turned by.
/// </summary>
public sealed class ArrowheadGeometryTests
{
    private const double Width = 2.0;

    /// <summary>The four types §5.2's rule covers; <c>arrow</c> is deliberately not among them.</summary>
    private static readonly ArrowheadType[] Closed =
    [
        ArrowheadType.Triangle, ArrowheadType.Stealth, ArrowheadType.Diamond, ArrowheadType.Oval,
    ];

    [Fact]
    public void FS_19_5_2s_measured_size_rule_is_the_one_this_type_implements()
    {
        // The FS text is the requirement, so the rule lives in FS-19 §5.2 and this suite holds the
        // implementation to the document rather than to a second copy of the numbers. Both halves
        // are parsed out of §5.2's own statement of it, which is the only place they are stated.
        string section = Fs19LineSection();

        Match k = Regex.Match(section, @"`k\(sm, med, lg\) = \((?<sm>\d+), (?<med>\d+), (?<lg>\d+)\)`");
        k.Success.ShouldBeTrue("FS-19 §5.2 no longer states k(sm, med, lg)");

        foreach ((string group, ArrowheadSize size) in ((string, ArrowheadSize)[])
            [("sm", ArrowheadSize.Small), ("med", ArrowheadSize.Medium), ("lg", ArrowheadSize.Large)])
        {
            double stated = double.Parse(k.Groups[group].Value, CultureInfo.InvariantCulture);
            ArrowheadGeometry.WidthMultiple(size).ShouldBe(stated, $"k({group}) is §5.2's");

            // §5.2 states one k with two arguments, so the two dimensions read the same table.
            ArrowheadGeometry.LengthMultiple(size).ShouldBe(stated, $"k({group}) sizes @len too");
        }

        // The clamp, which is the half a two-width probe could not have found. `max(w, 2 pt)` is
        // read off the document and then exercised on both sides of its own threshold.
        Match clamp = Regex.Match(section, @"`base\(w\) = max\(w, (?<floor>[\d.]+) pt\)`");
        clamp.Success.ShouldBeTrue("FS-19 §5.2 no longer states base(w)");

        double floor = double.Parse(clamp.Groups["floor"].Value, CultureInfo.InvariantCulture);
        ArrowheadGeometry.BasePt(floor / 4.0).ShouldBe(floor, 1e-12, "below the floor, base is the floor");
        ArrowheadGeometry.BasePt(floor).ShouldBe(floor, 1e-12, "at the floor, base is the floor");
        ArrowheadGeometry.BasePt(floor * 3.0).ShouldBe(floor * 3.0, 1e-12, "above it, base is the width");

        // Monotone and distinct, which is the property the geometry relies on: three sizes that
        // coincided would make @w and @len unobservable.
        ArrowheadGeometry.WidthMultiple(ArrowheadSize.Small)
            .ShouldBeLessThan(ArrowheadGeometry.WidthMultiple(ArrowheadSize.Medium));
        ArrowheadGeometry.WidthMultiple(ArrowheadSize.Medium)
            .ShouldBeLessThan(ArrowheadGeometry.WidthMultiple(ArrowheadSize.Large));
    }

    [Fact]
    public void FS_19_5_2s_placement_table_is_the_one_this_type_implements()
    {
        // §5.2's second table, row for row. Its two columns are one measurement read twice: the
        // record's §3.4 exports the distance the head reaches past the shaft Excel shortened the
        // line to, so "the shaft stops X before the end" and "reaches past by X" are the same X for
        // a head whose tip IS the line end. `diamond` and `oval` are the pair where they differ —
        // the shaft is not shortened at all and the head straddles the end point instead.
        string section = Fs19LineSection();

        foreach (string row in (string[])
        [
            "| `triangle` | `len − base/2` before the end | `len − base/2` |",
            "| `stealth` | `len − base` before the end | `len − base` |",
            "| `diamond` | at the end | `len/2` — the head is centred on the endpoint |",
            "| `oval` | at the end | `len/2` — the head is centred on the endpoint |",
        ])
        {
            section.ShouldContain(
                row,
                Case.Sensitive,
                $"FS-19 §5.2's placement table has to carry the row this type implements: {row}");
        }
    }

    [Theory]
    // type, @len, stroke width, expected inset, expected overhang. Every expectation is §5.2's
    // rule evaluated by hand at that cell rather than by the code under test: base = max(w, 2 pt),
    // len = k(@len) · base, k = (2, 3, 5).
    [InlineData(nameof(ArrowheadType.Triangle), nameof(ArrowheadSize.Small), 3.0, 4.5, 0.0)]
    [InlineData(nameof(ArrowheadType.Triangle), nameof(ArrowheadSize.Medium), 3.0, 7.5, 0.0)]
    [InlineData(nameof(ArrowheadType.Triangle), nameof(ArrowheadSize.Large), 6.0, 27.0, 0.0)]
    [InlineData(nameof(ArrowheadType.Triangle), nameof(ArrowheadSize.Small), 0.5, 3.0, 0.0)]
    [InlineData(nameof(ArrowheadType.Stealth), nameof(ArrowheadSize.Small), 3.0, 3.0, 0.0)]
    [InlineData(nameof(ArrowheadType.Stealth), nameof(ArrowheadSize.Medium), 3.0, 6.0, 0.0)]
    [InlineData(nameof(ArrowheadType.Stealth), nameof(ArrowheadSize.Medium), 6.0, 12.0, 0.0)]
    [InlineData(nameof(ArrowheadType.Diamond), nameof(ArrowheadSize.Small), 3.0, 0.0, 3.0)]
    [InlineData(nameof(ArrowheadType.Diamond), nameof(ArrowheadSize.Large), 6.0, 0.0, 15.0)]
    [InlineData(nameof(ArrowheadType.Oval), nameof(ArrowheadSize.Medium), 3.0, 0.0, 4.5)]
    [InlineData(nameof(ArrowheadType.Oval), nameof(ArrowheadSize.Large), 0.5, 0.0, 5.0)]
    [InlineData(nameof(ArrowheadType.Arrow), nameof(ArrowheadSize.Medium), 3.0, 0.0, 0.0)]
    public void A_heads_inset_and_overhang_are_FS_19_5_2s_two_columns(
        string type,
        string length,
        double lineWidthPt,
        double inset,
        double overhang)
    {
        Arrowhead head = ArrowheadGeometry.Build(
            Enum.Parse<ArrowheadType>(type),
            ArrowheadSize.Medium,
            Enum.Parse<ArrowheadSize>(length),
            lineWidthPt);

        string cell = FormattableString.Invariant($"{type} len={length} at {lineWidthPt} pt");
        head.InsetPt.ShouldBe(inset, 1e-12, $"{cell}: how far the shaft stops short");
        head.OverhangPt.ShouldBe(overhang, 1e-12, $"{cell}: how far the tip sits past the end");

        // @w does not move either number: §5.2's placement column is a function of `len` and `base`
        // and of neither head width, which is what makes the two attributes independent.
        Arrowhead wide = ArrowheadGeometry.Build(
            Enum.Parse<ArrowheadType>(type),
            ArrowheadSize.Large,
            Enum.Parse<ArrowheadSize>(length),
            lineWidthPt);

        wide.InsetPt.ShouldBe(inset, 1e-12, cell);
        wide.OverhangPt.ShouldBe(overhang, 1e-12, cell);
    }

    [Theory]
    [InlineData(nameof(ArrowheadType.Triangle), true)]
    [InlineData(nameof(ArrowheadType.Stealth), true)]
    [InlineData(nameof(ArrowheadType.Diamond), true)]
    [InlineData(nameof(ArrowheadType.Oval), true)]
    [InlineData(nameof(ArrowheadType.Arrow), false)]
    public void Four_of_the_five_heads_are_filled_and_arrow_is_stroked(string type, bool filled)
    {
        // FS-19 §5.3: `arrow` is the one open head — a chevron with no back edge — and therefore
        // the one stroked one. §5 rule 2's inset is keyed off that, and §5.2 then states which
        // filled head earns which inset; two of the four earn none.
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
        }
        else
        {
            head.Segments.ShouldNotContain(static s => s.Cmd == 'Z', $"{type} is an open chevron");
            head.InsetPt.ShouldBe(0.0, "a stroked head is drawn over the line end, not in place of it");
            head.OverhangPt.ShouldBe(0.0);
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
        head.OverhangPt.ShouldBe(0.0);
        head.Filled.ShouldBeFalse();
    }

    [Fact]
    public void A_width_that_is_not_a_drawn_one_draws_nothing()
    {
        // §5.2's rule is stated over the DRAWN line width, and a stroke that paints nothing has no
        // end for a head to sit on. Note that the clamp would otherwise answer here — base(0) is
        // 2 pt — so this is a deliberate refusal rather than an arithmetic consequence.
        foreach (double width in (double[])[0.0, -1.0, double.NaN, double.PositiveInfinity])
        {
            string which = width.ToString("R", CultureInfo.InvariantCulture);
            Arrowhead head = ArrowheadGeometry.Build(
                ArrowheadType.Triangle, ArrowheadSize.Medium, ArrowheadSize.Medium, width);

            head.Segments.ShouldBeEmpty(which);
            head.InsetPt.ShouldBe(0.0, which);
            head.OverhangPt.ShouldBe(0.0, which);
        }
    }

    [Fact]
    public void Every_head_has_its_tip_at_the_origin_with_its_body_behind_it()
    {
        // The frame contract: tip at (0, 0), +x the way the head points, so the body is at x ≤ 0.
        // A caller places a head by composing a rotation for the tangent with a translation, and
        // that only works if the frame is this one. Where the tip then sits relative to the line
        // end is Arrowhead.OverhangPt's business and not the outline's.
        foreach (ArrowheadType type in (ArrowheadType[])[.. Closed, ArrowheadType.Arrow])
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
    public void A_heads_size_is_the_stated_multiple_of_the_base_width()
    {
        // med/med at a 2 pt width is three bases each way: 6 pt long and 6 pt across.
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
        stubbyBounds.W.ShouldBe(4.0, 1e-12, "len sm is two bases");
        stubbyBounds.H.ShouldBe(10.0, 1e-12, "w lg is five bases");
    }

    [Fact]
    public void Below_two_points_the_head_stops_shrinking_with_the_stroke()
    {
        // §5.2's clamp, and the model it refutes. A head that scaled linearly with the width would
        // be 3.5 pt long at 0.5 pt for `sm` (k · (1.5 + w/2)); the measured ladder at 0.5 pt is the
        // same {4, 6, 10} it is at 1 pt and at 2 pt. Both discriminating widths were exported.
        foreach (ArrowheadType type in Closed)
        {
            Arrowhead thin = ArrowheadGeometry.Build(type, ArrowheadSize.Small, ArrowheadSize.Small, 0.5);
            Arrowhead atFloor = ArrowheadGeometry.Build(type, ArrowheadSize.Small, ArrowheadSize.Small, 2.0);

            PathBounds.TryMeasure(thin.Segments, out IrRect thinBounds).ShouldBeTrue(type.ToString());
            PathBounds.TryMeasure(atFloor.Segments, out IrRect floorBounds).ShouldBeTrue(type.ToString());

            thinBounds.W.ShouldBe(floorBounds.W, 1e-12, $"{type} at 0.5 pt is the 2 pt head");
            thinBounds.H.ShouldBe(floorBounds.H, 1e-12, type.ToString());
            thinBounds.W.ShouldBe(4.0, 1e-12, $"{type}: two bases, not 3.5 pt");

            // Above the floor it does track the width again, which is the other half of the clamp.
            Arrowhead thick = ArrowheadGeometry.Build(type, ArrowheadSize.Small, ArrowheadSize.Small, 6.0);
            PathBounds.TryMeasure(thick.Segments, out IrRect thickBounds).ShouldBeTrue(type.ToString());
            thickBounds.W.ShouldBe(12.0, 1e-12, $"{type} at 6 pt is two 6 pt bases");
        }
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
        open.ShouldBeGreaterThan(0, "FS-19 §5 is where the arrowhead rule lives");

        int close = document.IndexOf("\n## 6.", open, StringComparison.Ordinal);
        close.ShouldBeGreaterThan(open);

        return document[open..close];
    }
}
