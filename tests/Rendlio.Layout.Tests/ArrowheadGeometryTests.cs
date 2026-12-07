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
    // type, how far past the line end the tip sits at med/med on a 2 pt stroke. FS-19 §5.3 states
    // it: "at the line end for `triangle` and `stealth`, and `len/2` beyond it for `diamond` and
    // `oval`". base = max(2, 2) = 2 and len = k(med) · base = 6, so `len/2` is 3 — derived here by
    // hand rather than read back off the code under test.
    [InlineData(nameof(ArrowheadType.Triangle), 0.0)]
    [InlineData(nameof(ArrowheadType.Stealth), 0.0)]
    [InlineData(nameof(ArrowheadType.Diamond), 3.0)]
    [InlineData(nameof(ArrowheadType.Oval), 3.0)]
    public void A_placed_head_tips_at_the_line_end_or_straddles_it(string type, double past)
    {
        const double End = 100.0;
        const double Len = 6.0;

        // §5.3 states it in prose rather than in a row, and the prose wraps, so the section is
        // read with its line breaks collapsed. The FS text stays the requirement either way: move
        // the sentence and this goes red rather than drifting.
        Regex.Replace(Fs19LineSection(), @"\s+", " ").ShouldContain(
            "at the line end for `triangle` and `stealth`, and `len/2` beyond it for `diamond` and `oval`",
            Case.Sensitive,
            "FS-19 §5.3 says which tip sits where, and this theory's rows are that sentence");

        Arrowhead head = ArrowheadGeometry.Build(
            Enum.Parse<ArrowheadType>(type), ArrowheadSize.Medium, ArrowheadSize.Medium, Width);

        ImmutableArray<IrPathSeg> placed = Place(head, Rightward(End), atStart: false);

        // The outline's first command is the tip for all four closed heads, so the placed tip is
        // where the composition put it. The line is axis-aligned, so cos is 1 and sin is 0 and
        // every coefficient of the composed matrix is exact.
        placed[0].Cmd.ShouldBe('M');
        placed[0].Args[0].ShouldBe(End + past, 1e-12, $"{type}: where §5.3 puts the tip");
        placed[0].Args[1].ShouldBe(0.0, 1e-12, $"{type}: and it stays on the line");

        PathBounds.TryMeasure(placed, out IrRect bounds).ShouldBeTrue(type);
        bounds.W.ShouldBe(Len, 1e-9, $"{type}: a head is len long wherever it is placed");
        (bounds.X + bounds.W).ShouldBe(End + past, 1e-9, $"{type}: its front edge");

        // §5.3's own word for the `len/2` pair, and the half a tip assertion cannot state: centred
        // means the end point bisects the head, not that it is one of the head's own ends.
        double centre = bounds.X + (bounds.W / 2.0);
        if (past > 0.0)
        {
            centre.ShouldBe(End, 1e-9, $"{type} is centred on the endpoint");
        }
        else
        {
            centre.ShouldBe(End - (Len / 2.0), 1e-9, $"{type} sits wholly behind the endpoint");
            bounds.X.ShouldBe(End - Len, 1e-9, $"{type}: its back edge");
        }
    }

    [Fact]
    public void A_placed_heads_overhang_runs_along_the_line_and_not_along_the_page()
    {
        // The one assertion that separates "translate along the frame's +x" from "translate along
        // the page's": on a line that leaves downward the two are perpendicular. A `diamond`
        // med/med on a 2 pt stroke overhangs by 3, so its tip belongs at (0, 53); a page-space
        // shift puts it at (3, 50) and every other assertion in this file still passes.
        Arrowhead head = ArrowheadGeometry.Build(
            ArrowheadType.Diamond, ArrowheadSize.Medium, ArrowheadSize.Medium, Width);

        head.OverhangPt.ShouldBe(3.0, 1e-12);

        ImmutableArray<IrPathSeg> down = Place(
            head,
            [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [0.0, 50.0])],
            atStart: false);

        down[0].Args[0].ShouldBe(0.0, 1e-12, "the tip stays on the line");
        down[0].Args[1].ShouldBe(53.0, 1e-12, "three points past its end, down the page");

        // And on a diagonal, where neither axis alone answers: three points along (1, 1)/√2.
        double diagonal = 3.0 / Math.Sqrt(2.0);
        ImmutableArray<IrPathSeg> slanted = Place(
            head,
            [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [10.0, 10.0])],
            atStart: false);

        slanted[0].Args[0].ShouldBe(10.0 + diagonal, 1e-12);
        slanted[0].Args[1].ShouldBe(10.0 + diagonal, 1e-12);
    }

    [Fact]
    public void A_head_end_and_a_tail_end_carry_their_overhangs_out_of_opposite_ends()
    {
        // The sign. An `a:headEnd` sits at the path's first point pointing back out of it, so in
        // page space its overhang runs the other way than an `a:tailEnd`'s — and a composition that
        // read the overhang as a page-space +x, or negated it once, would put one of the two heads
        // three points INSIDE the line rather than three past it, which leaves the other one right.
        Arrowhead head = ArrowheadGeometry.Build(
            ArrowheadType.Diamond, ArrowheadSize.Medium, ArrowheadSize.Medium, Width);

        ImmutableArray<IrPathSeg> line = Rightward(100.0);
        ImmutableArray<IrPathSeg> tail = Place(head, line, atStart: false);
        ImmutableArray<IrPathSeg> start = Place(head, line, atStart: true);

        tail[0].Args[0].ShouldBe(103.0, 1e-12, "the tail end's tip");
        start[0].Args[0].ShouldBe(-3.0, 1e-12, "the head end's tip");

        PathBounds.TryMeasure(start, out IrRect at).ShouldBeTrue();
        PathBounds.TryMeasure(tail, out IrRect to).ShouldBeTrue();
        (to.X + to.W - at.X).ShouldBe(106.0, 1e-9, "a 100 pt line wearing two med diamonds");
    }

    [Theory]
    [InlineData(nameof(ArrowheadType.Triangle), nameof(ArrowheadSize.Small))]
    [InlineData(nameof(ArrowheadType.Triangle), nameof(ArrowheadSize.Medium))]
    [InlineData(nameof(ArrowheadType.Triangle), nameof(ArrowheadSize.Large))]
    [InlineData(nameof(ArrowheadType.Diamond), nameof(ArrowheadSize.Small))]
    [InlineData(nameof(ArrowheadType.Diamond), nameof(ArrowheadSize.Large))]
    [InlineData(nameof(ArrowheadType.Oval), nameof(ArrowheadSize.Medium))]
    [InlineData(nameof(ArrowheadType.Oval), nameof(ArrowheadSize.Large))]
    public void The_shaft_stops_inside_the_head_it_meets(string type, string length)
    {
        // FS-19 §5 rule 2: a filled head insets the line end "so the stroke stops where the head
        // begins rather than running through it". Placed, that is a statement about §5.2's inset
        // and §5.3's outline at once, and it is why the inset is a measurement rather than a
        // rounding — a stop short of the head's back would show the stroke's own cap in the gap.
        //
        // `stealth` is deliberately not in this theory, and the arithmetic says why. Its back is
        // notched forward to 0.6 · len (§5.3), so along the centreline its material stops there,
        // while §5.2 stops the shaft at len − base; the two meet only while k(@len) ≤ 2.5, so at
        // `med` the stop is 0.2 base behind the notch and at `lg` a whole base behind it. FS-19
        // OPEN-35 already records that the same row does not reproduce the record's own `len="lg"`
        // readings — and the measured stop there, len − 2 · base, is exactly 0.6 · len. The re-fit
        // that closes OPEN-35 is what settles whether `stealth` joins this theory.
        const double End = 100.0;

        Arrowhead head = ArrowheadGeometry.Build(
            Enum.Parse<ArrowheadType>(type),
            ArrowheadSize.Medium,
            Enum.Parse<ArrowheadSize>(length),
            Width);

        ImmutableArray<IrPathSeg> placed = Place(head, Rightward(End), atStart: false);
        PathBounds.TryMeasure(placed, out IrRect bounds).ShouldBeTrue(type);

        // These three heads are solid across their whole extent at y = 0, so the placed bounds are
        // the material the shaft meets; `stealth`, whose notch makes that false, is excluded above.
        double stop = End - head.InsetPt;
        stop.ShouldBeGreaterThan(bounds.X, $"{type} {length}: the shaft reaches the head's back");
        stop.ShouldBeLessThanOrEqualTo(
            bounds.X + bounds.W, $"{type} {length}: and does not run out past its tip");
    }

    [Fact]
    public void A_value_outside_either_enumeration_is_refused_rather_than_drawn()
    {
        // Both switches end in a throwing arm rather than in a default head. An `ST_LineEndType` or
        // `ST_LineEndWidth` this type does not know is a caller defect and not file content — the
        // parse that produced it is what screens the markup — and answering some head anyway would
        // be geometry no file asked for. Nothing had reached those arms.
        const ArrowheadSize outsideSize = (ArrowheadSize)99;
        const ArrowheadType outsideType = (ArrowheadType)99;

        Should.Throw<ArgumentOutOfRangeException>(() => ArrowheadGeometry.WidthMultiple(outsideSize));
        Should.Throw<ArgumentOutOfRangeException>(() => ArrowheadGeometry.LengthMultiple(outsideSize));
        Should.Throw<ArgumentOutOfRangeException>(() => ArrowheadGeometry.Build(
            outsideType, ArrowheadSize.Medium, ArrowheadSize.Medium, Width));
    }

    /// <summary>A line from the origin along <c>+x</c>, ending at <paramref name="end"/>.</summary>
    private static ImmutableArray<IrPathSeg> Rightward(double end) =>
        [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [end, 0.0])];

    /// <summary>
    /// A head placed at a line's end — <see cref="Arrowhead.OverhangPt"/> applied first, then
    /// <see cref="ArrowheadGeometry.TryFrameFor"/>'s transform — which is the composition
    /// <see cref="Arrowhead.OverhangPt"/>'s own remarks describe and the one RE-1162 phase 4b makes.
    /// </summary>
    /// <remarks>
    /// Every part is measured alone above: <see cref="ArrowheadGeometry.Build"/>'s outline has its
    /// tip at the origin whatever the type, and the two placement lengths are asserted as bare
    /// numbers. None of that sees the placement, and §5.2's second column only means anything once
    /// it does — an overhang carried along the page's <c>+x</c> instead of the frame's, applied
    /// with the wrong sign, or folded in on top of the inset satisfies every other assertion in
    /// this file and still puts each closed head half its own length off the line it belongs to.
    /// </remarks>
    private static ImmutableArray<IrPathSeg> Place(
        Arrowhead head,
        ImmutableArray<IrPathSeg> line,
        bool atStart)
    {
        ArrowheadGeometry.TryFrameFor(line, atStart, out EngineTransform frame).ShouldBeTrue();

        // Compose(outer, inner) applies inner first, so this reads "shift along the head's own +x,
        // then turn for the tangent and translate to the line's end".
        return PathTransform.Apply(
            head.Segments,
            EngineTransform.Compose(
                frame,
                new EngineTransform(1.0, 0.0, 0.0, 1.0, head.OverhangPt, 0.0)));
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

    [Fact]
    public void The_triangle_diamond_and_arrow_outlines_are_FS_19_5_3s_rows()
    {
        // §5.3's table states each head's vertices, and until now only two properties of them were
        // asserted: the tip at the origin and the extents. Both are satisfied by any outline
        // inscribed in the same box with a vertex at (0, 0) — a `diamond` whose flanks sit at
        // −len/3, an `arrow` whose tip is one of its ends rather than its middle. The rows below
        // are the table read literally, at med/med on a 2 pt stroke: base is 2 pt, so len and w are
        // three bases each and the half-width is three points.
        const double Len = 6.0;
        const double Half = 3.0;

        string section = Fs19LineSection();
        foreach (string row in (string[])
        [
            "| `triangle` | tip, then the two back corners at `−len` | filled |",
            "| `diamond` | tip, the two flanks at `−len/2`, the tail at `−len` | filled |",
            "| `arrow` | an open chevron: the two back corners and the tip, no back edge | **stroked** |",
        ])
        {
            section.ShouldContain(row, Case.Sensitive, $"FS-19 §5.3's row is the requirement: {row}");
        }

        Outline(ArrowheadType.Triangle).ShouldBe("MLLZ");
        Vertex(ArrowheadType.Triangle, 0).ShouldBe((0.0, 0.0), "the tip");
        Vertex(ArrowheadType.Triangle, 1).ShouldBe((-Len, -Half), "a back corner at −len");
        Vertex(ArrowheadType.Triangle, 2).ShouldBe((-Len, Half), "and the other");

        // The flanks are the row's own `−len/2` rather than merely somewhere between tip and tail:
        // they are what makes the outline a rhombus and not an arbitrary quadrilateral, and they
        // are on the axis' two sides in the order that keeps it convex.
        Outline(ArrowheadType.Diamond).ShouldBe("MLLLZ");
        Vertex(ArrowheadType.Diamond, 0).ShouldBe((0.0, 0.0), "the tip");
        Vertex(ArrowheadType.Diamond, 1).ShouldBe((-Len / 2.0, -Half), "a flank at −len/2");
        Vertex(ArrowheadType.Diamond, 2).ShouldBe((-Len, 0.0), "the tail at −len, on the axis");
        Vertex(ArrowheadType.Diamond, 3).ShouldBe((-Len / 2.0, Half), "and the other flank");

        // `arrow`'s tip is its MIDDLE vertex, which is what "the two back corners and the tip" with
        // no back edge means: a chevron opening backwards. The same three points with the tip at
        // either end is a V opening sideways — same extents, same tip, still stroked, still no `Z`.
        Outline(ArrowheadType.Arrow).ShouldBe("MLL");
        Vertex(ArrowheadType.Arrow, 0).ShouldBe((-Len, -Half), "a back corner");
        Vertex(ArrowheadType.Arrow, 1).ShouldBe((0.0, 0.0), "the tip, between them");
        Vertex(ArrowheadType.Arrow, 2).ShouldBe((-Len, Half), "and the other corner");
    }

    [Fact]
    public void The_stealth_heads_back_is_notched_forward_to_FS_19_5_3s_fraction()
    {
        // §5.3's `stealth` row is "the same, with the back notched forward to `0.6 · len`" — "the
        // same" being `triangle`'s. That notch is the ONLY thing that distinguishes the two types
        // at one size: the tip, the extents, the fill flag, the `Z` and both of §5.2's placement
        // lengths are identical, so every other assertion in this file is satisfied by a `stealth`
        // whose notch sits anywhere at all — including on the back edge, where it IS a triangle.
        // Measured: with the notch moved to `−len` the whole assembly stayed green.
        //
        // The fraction is parsed out of the document rather than restated here, so moving §5.3's
        // number reddens this instead of leaving the code quietly contradicting it.
        const double Len = 6.0;
        const double Half = 3.0;

        Match notch = Regex.Match(Fs19LineSection(), @"the back notched forward to `(?<f>[\d.]+) · len`");
        notch.Success.ShouldBeTrue("FS-19 §5.3 no longer states where the back is notched to");

        double fraction = double.Parse(notch.Groups["f"].Value, CultureInfo.InvariantCulture);
        fraction.ShouldBeGreaterThan(0.0, "a notch at the tip would leave no head");
        fraction.ShouldBeLessThan(1.0, "a notch at the back edge would be a triangle");

        // §5.3's row, vertex for vertex and in order. The order is half the statement: the notch
        // between the two back corners is what makes the outline a concave kite, and the same four
        // vertices in any other order are a bowtie.
        Outline(ArrowheadType.Stealth).ShouldBe("MLLLZ");
        Vertex(ArrowheadType.Stealth, 0).ShouldBe((0.0, 0.0), "the tip");
        Vertex(ArrowheadType.Stealth, 1).ShouldBe((-Len, -Half), "a back corner at −len");
        Vertex(ArrowheadType.Stealth, 2).X
            .ShouldBe(-fraction * Len, 1e-12, "the notch, at §5.3's fraction of len");
        Vertex(ArrowheadType.Stealth, 2).Y.ShouldBe(0.0, 1e-12, "and on the axis");
        Vertex(ArrowheadType.Stealth, 3).ShouldBe((-Len, Half), "and the other back corner");

        // "The same" — the tip and the two back corners ARE `triangle`'s, so the notch is the whole
        // of the difference between the two rows.
        Vertex(ArrowheadType.Stealth, 0).ShouldBe(Vertex(ArrowheadType.Triangle, 0));
        Vertex(ArrowheadType.Stealth, 1).ShouldBe(Vertex(ArrowheadType.Triangle, 1));
        Vertex(ArrowheadType.Stealth, 3).ShouldBe(Vertex(ArrowheadType.Triangle, 2));

        // And the consequence, in a quantity no single coordinate carries: notching the back
        // forward to `f · len` cuts a triangle of base `w` and height `(1 − f) · len` off a head of
        // base `w` and height `len`, so what is left is `f` of the triangle's area. A notch out of
        // order gives a bowtie, whose shoelace sum does not come to this.
        SignedArea(ArrowheadType.Stealth)
            .ShouldBe(fraction * SignedArea(ArrowheadType.Triangle), 1e-9, "f of the triangle's");
    }

    [Theory]
    // @w, @len. med/med is the circle, where a control offset taken from the wrong radius would be
    // invisible; the two mixed rows are the ellipses. At `w="lg" len="sm"` the head is 4 pt long
    // and 10 across, so an offset off the wrong radius reaches past the tip instead of behind it.
    [InlineData(nameof(ArrowheadSize.Medium), nameof(ArrowheadSize.Medium))]
    [InlineData(nameof(ArrowheadSize.Large), nameof(ArrowheadSize.Small))]
    [InlineData(nameof(ArrowheadSize.Small), nameof(ArrowheadSize.Large))]
    public void The_oval_head_is_an_ellipse_and_not_a_blob_of_the_same_extents(string width, string length)
    {
        // `oval` is the one curved head, and its shape is the one thing no other assertion in this
        // file reaches: the tip, the extents, the fill flag, the `Z` and both of §5.2's placement
        // lengths are satisfied by any four cubics inscribed in the same box. Measured: with the
        // control offset at 0.35 · r instead of κ the whole assembly stayed green.
        Fs19LineSection().ShouldContain(
            "| `oval` | an ellipse `len` × `w`, its rightmost point at the tip | filled |",
            Case.Sensitive,
            "FS-19 §5.3's row is the requirement this measures");

        ArrowheadSize w = Enum.Parse<ArrowheadSize>(width);
        ArrowheadSize l = Enum.Parse<ArrowheadSize>(length);
        double basePt = ArrowheadGeometry.BasePt(Width);
        double rx = ArrowheadGeometry.LengthMultiple(l) * basePt / 2.0;
        double ry = ArrowheadGeometry.WidthMultiple(w) * basePt / 2.0;

        // §5.3: the rightmost point is the tip, so the centre is one x-radius behind the origin.
        double cx = -rx;

        Arrowhead head = ArrowheadGeometry.Build(ArrowheadType.Oval, w, l, Width);

        // The sharp half — a quarter-turn cubic's own midpoint. `k = 4/3·tan(θ/4)` (FS-05 §3.3) is
        // derived by making `P(½)` land ON the arc, and `P(½) = (P₀ + 3C₁ + 3C₂ + P₃)/8`, so for
        // that k each of the four midpoints is on the ellipse to the last bit and for any other k
        // it is not. At k = 0.5 — the plausible wrong constant — the midpoint sits 2.8 % inside.
        (double X, double Y) from = (head.Segments[0].Args[0], head.Segments[0].Args[1]);
        int quarters = 0;
        foreach (IrPathSeg segment in head.Segments)
        {
            if (segment.Cmd != 'C')
            {
                continue;
            }

            double midX =
                (from.X + (3.0 * segment.Args[0]) + (3.0 * segment.Args[2]) + segment.Args[4]) / 8.0;
            double midY =
                (from.Y + (3.0 * segment.Args[1]) + (3.0 * segment.Args[3]) + segment.Args[5]) / 8.0;

            Radius(midX, midY).ShouldBe(1.0, 1e-12, $"quarter {quarters}'s midpoint is on the ellipse");
            from = (segment.Args[4], segment.Args[5]);
            quarters++;
        }

        quarters.ShouldBe(4, "an ellipse is four cubics — FS-05 §3.3 splits at 90°");

        // The broad half — every point of the flattened curve and not only the four that k is
        // fitted at. The bound is the two errors it has to admit: the four-cubic approximation's
        // own outward bulge, under 3 · 10⁻⁴ of the radius, and the flattening's inward chord sag,
        // at most the tolerance in points. It stays some thirty times tighter than the k = 0.5
        // defect above, which is what makes it a measurement rather than a shrug.
        const double FlattenTolerancePt = 1e-4;
        double bound = 3e-4 + (FlattenTolerancePt / Math.Min(rx, ry));

        ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
            BezierFlattening.Flatten(head.Segments, FlattenTolerancePt);

        runs.Length.ShouldBe(1, "one closed run");
        runs[0].Length.ShouldBeGreaterThan(64, "a curve resolved this finely is not four chords");

        double worst = 0.0;
        foreach ((double x, double y) in runs[0])
        {
            worst = Math.Max(worst, Math.Abs(Radius(x, y) - 1.0));
        }

        worst.ShouldBeLessThan(
            bound,
            FormattableString.Invariant(
                $"the flattened {rx * 2.0} × {ry * 2.0} pt head departs the ellipse by {worst}"));

        double Radius(double x, double y)
        {
            double u = (x - cx) / rx;
            double v = y / ry;
            return Math.Sqrt((u * u) + (v * v));
        }
    }

    [Fact]
    public void A_head_end_reads_the_paths_first_run_and_a_tail_end_its_last()
    {
        // `TryControlPolygon`'s documented contract, and the one thing a single-run path cannot
        // state. On every other path in this file the first run and the last are the same one, so a
        // selection that read them the other way round is invisible — measured: swapping them left
        // the whole assembly green — and on a two-run outline it puts both heads on the wrong
        // stroke, at the wrong point, pointing the wrong way.
        ImmutableArray<IrPathSeg> two =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('L', [10.0, 0.0]),
            new IrPathSeg('M', [100.0, 100.0]),
            new IrPathSeg('L', [100.0, 110.0]),
        ];

        ArrowheadGeometry.TryFrameFor(two, atStart: true, out EngineTransform first).ShouldBeTrue();
        first.E.ShouldBe(0.0, 1e-12, "the head end is the FIRST run's first point");
        first.F.ShouldBe(0.0, 1e-12);
        first.A.ShouldBe(-1.0, 1e-12, "pointing back out of that run, not along the last one");
        first.B.ShouldBe(0.0, 1e-12);

        ArrowheadGeometry.TryFrameFor(two, atStart: false, out EngineTransform last).ShouldBeTrue();
        last.E.ShouldBe(100.0, 1e-12, "the tail end is the LAST run's last point");
        last.F.ShouldBe(110.0, 1e-12);
        last.A.ShouldBe(0.0, 1e-12, "pointing on down the page");
        last.B.ShouldBe(1.0, 1e-12);

        // A run of one point draws nothing, so it is not a run a head can sit on: the bare moveTo
        // leading the path below is skipped, and the head end is the next run's start instead of it.
        ImmutableArray<IrPathSeg> stray = [new IrPathSeg('M', [5.0, 5.0]), .. two];

        ArrowheadGeometry.TryFrameFor(stray, atStart: true, out EngineTransform skipped).ShouldBeTrue();
        skipped.E.ShouldBe(0.0, 1e-12, "a bare moveTo is not a run");
        skipped.F.ShouldBe(0.0, 1e-12);
        skipped.A.ShouldBe(-1.0, 1e-12);
    }

    [Fact]
    public void A_closed_runs_end_tangent_is_the_edge_Z_draws()
    {
        // `TryControlPolygon` appends `Z`'s closing edge as a leg, which is the reading FS-06 §13
        // rule 4 asks for — `Z` DRAWS that edge rather than implying a line already there — so a
        // closed run's end tangent is the closing edge and not the last stated segment's. The
        // triangle below leaves its last vertex along (−1, −1)/√2 back to the origin; a walk that
        // stopped at the last stated vertex would read (0, 1), and the two are 135° apart.
        ImmutableArray<IrPathSeg> closed =
        [
            new IrPathSeg('M', [0.0, 0.0]),
            new IrPathSeg('L', [10.0, 0.0]),
            new IrPathSeg('L', [10.0, 10.0]),
            new IrPathSeg('Z', []),
        ];

        ArrowheadGeometry.TryFrameFor(closed, atStart: false, out EngineTransform tail).ShouldBeTrue();

        tail.E.ShouldBe(0.0, 1e-12, "a closed run ends where it began");
        tail.F.ShouldBe(0.0, 1e-12);

        double diagonal = -1.0 / Math.Sqrt(2.0);
        tail.A.ShouldBe(diagonal, 1e-12, "the last leg is the closing edge");
        tail.B.ShouldBe(diagonal, 1e-12);
    }

    [Fact]
    public void A_path_the_walk_cannot_read_has_no_frame()
    {
        // FS-08 §3.1 admits `M`, `L`, `C` and `Z` and nothing else, and the walk answers a fifth
        // command by refusing rather than by skipping it. The path below is written so that those
        // two answers differ: it has a usable run BEFORE the command the walk cannot read, so a
        // walk that merely skipped it would hand back a frame at (10, 0) — a head placed twenty
        // points short of a path that runs to (30, 10), and pointing the wrong way. Nothing in the
        // engine produces one, since FS-06 §13 rule 3 raises a quadratic to a cubic before the IR,
        // so this is the contract rather than a live path and this is the arm that keeps it one.
        ArrowheadGeometry.TryFrameFor(
            [
                new IrPathSeg('M', [0.0, 0.0]),
                new IrPathSeg('L', [10.0, 0.0]),
                new IrPathSeg('Q', [20.0, 0.0, 30.0, 10.0]),
            ],
            atStart: false,
            out _).ShouldBeFalse("a quadratic never reaches the IR");

        // And a coordinate that is not a number. The refusal is on the LEG rather than on the
        // vertex, which is why an infinity refuses too: the difference of two of them overflows
        // rather than merely being large, and a head turned by a NaN tangent would put a whole
        // shape's worth of coordinates beyond the validator.
        foreach (double bad in (double[])[double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            string which = bad.ToString("R", CultureInfo.InvariantCulture);

            ArrowheadGeometry.TryFrameFor(
                [new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [bad, 0.0])],
                atStart: false,
                out _).ShouldBeFalse(which);

            ArrowheadGeometry.TryFrameFor(
                [new IrPathSeg('M', [bad, 0.0]), new IrPathSeg('L', [1.0, 0.0])],
                atStart: true,
                out _).ShouldBeFalse(which);
        }
    }

    /// <summary>A med/med head's command letters, in order — <c>"MLLZ"</c> and the like.</summary>
    private static string Outline(ArrowheadType type) => string.Concat(
        ArrowheadGeometry.Build(type, ArrowheadSize.Medium, ArrowheadSize.Medium, Width)
            .Segments.Select(static segment => segment.Cmd));

    /// <summary>One vertex of a med/med head's outline, by index over its <c>M</c>/<c>L</c> points.</summary>
    private static (double X, double Y) Vertex(ArrowheadType type, int index) => Vertices(type)[index];

    /// <summary>
    /// The shoelace sum of a med/med head's outline, halved — signed, so the vertex ORDER is part
    /// of what it measures, which is what lets a bowtie tell itself apart from a kite.
    /// </summary>
    private static double SignedArea(ArrowheadType type)
    {
        (double X, double Y)[] vertices = Vertices(type);

        double sum = 0.0;
        for (int i = 0; i < vertices.Length; i++)
        {
            (double X, double Y) a = vertices[i];
            (double X, double Y) b = vertices[(i + 1) % vertices.Length];
            sum += (a.X * b.Y) - (b.X * a.Y);
        }

        return sum / 2.0;
    }

    /// <summary>A med/med head's <c>M</c>/<c>L</c> vertices, in path order.</summary>
    private static (double X, double Y)[] Vertices(ArrowheadType type) =>
    [
        .. ArrowheadGeometry.Build(type, ArrowheadSize.Medium, ArrowheadSize.Medium, Width)
            .Segments
            .Where(static segment => segment.Cmd is 'M' or 'L')
            .Select(static segment => (segment.Args[0], segment.Args[1])),
    ];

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
