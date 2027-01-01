using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §2's geometry engine: every preset evaluated over four boxes and every adjust
/// extreme, the arithmetic of the presets whose numbers the FS or the standard states, and the
/// refusals §2.3 rule 7 specifies.
/// </summary>
public sealed class ShapeOutlineTests
{
    /// <summary>
    /// The boxes every preset is evaluated over: a unit square, two rectangles the other way up
    /// from each other, and a half-point square.
    /// </summary>
    /// <remarks>
    /// The two rectangles are what separate <c>ss</c> from <c>ls</c> in both directions, and the
    /// half-point one is the smallest box a 96-dpi page can carry less than one pixel of — a
    /// guide chain that underflows does it there first.
    /// </remarks>
    public static TheoryData<string> Presets
    {
        get
        {
            TheoryData<string> data = [];
            foreach (string preset in Fs19Presets.Names)
            {
                data.Add(preset);
            }

            return data;
        }
    }

    private static readonly (double W, double H)[] Boxes =
    [
        (1.0, 1.0),
        (100.0, 50.0),
        (50.0, 100.0),
        (0.5, 0.5),
    ];

    [Theory]
    [MemberData(nameof(Presets))]
    public void Every_preset_evaluates_to_valid_finite_IR_at_its_own_defaults(string preset)
    {
        // The load-bearing claim: a preset at the adjust values its own definition states has to
        // draw, at every box, with no refusal. This is what a file that says
        // `<a:prstGeom prst="star5"/>` and nothing else gets.
        PresetGeometryDefinition definition = Definition(preset);

        foreach ((double w, double h) in Boxes)
        {
            ShapeOutline.TryBuild(definition, w, h, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
                .ShouldBeTrue(Describe(preset, w, h, null, refusal));
            refusal.ShouldBeNull();
            outline.ShouldNotBeEmpty($"{preset} draws nothing at its defaults");

            AssertValidIr(outline, Describe(preset, w, h, null, null));
        }
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void Every_preset_either_draws_or_refuses_cleanly_at_every_adjust_extreme(string preset)
    {
        // FS-19 §2.3 rule 7's contract at the edges of the adjust domain, which is where the
        // standard's own guide chains go degenerate: `parallelogram` at `adj="0"` computes
        // `a = pin 0 adj 100000` = 0, then `x2` = 0, then divides by it. That is a value a real file
        // may state — the pin admits it — so the refusal is the specified behaviour and not a hole.
        // What has to hold at EVERY adjust value is the shape of the outcome: valid finite IR, or a
        // typed refusal with an empty outline, and in neither case a throw or a half-built path.
        PresetGeometryDefinition definition = Definition(preset);

        foreach ((double w, double h) in Boxes)
        {
            foreach (IReadOnlyDictionary<string, double> adjusts in AdjustExtremes(definition))
            {
                string where = Describe(preset, w, h, adjusts, null);

                ImmutableArray<ShapeSubpath> outline = default;
                GeometryRefusal? refusal = null;
                bool built = Should.NotThrow(
                    () => ShapeOutline.TryBuild(definition, w, h, adjusts, out outline, out refusal),
                    where);

                if (built)
                {
                    refusal.ShouldBeNull(where);
                    AssertValidIr(outline, where);
                }
                else
                {
                    refusal.ShouldNotBeNull(where);
                    outline.ShouldBeEmpty(
                        $"{where}: rule 7 draws nothing in the outline, so a refusal may not leave "
                        + "a partial path behind");
                }
            }
        }
    }

    [Fact]
    public void The_presets_that_refuse_at_an_adjust_extreme_are_these_sixteen_and_no_others()
    {
        // The census the theory above cannot take, because each of its rows sees one preset. Named
        // rather than counted: a change that made one more preset refuse, or made one of these
        // stop refusing, is a change in what the engine draws for a real file and has to be looked
        // at rather than absorbed. Every entry here is a division by zero or an `at2 0 0` inside
        // the standard's OWN definition at an adjust value its own `pin` admits — nothing in this
        // list is a decision of ours except the disposition, which is FS-19 §2.3 rule 7's.
        List<string> refusing = [];
        foreach (string preset in Fs19Presets.Names)
        {
            PresetGeometryDefinition definition = Definition(preset);
            bool refused = false;
            foreach ((double w, double h) in Boxes)
            {
                foreach (IReadOnlyDictionary<string, double> adjusts in AdjustExtremes(definition))
                {
                    if (!ShapeOutline.TryBuild(definition, w, h, adjusts, out _, out _))
                    {
                        refused = true;
                    }
                }
            }

            if (refused)
            {
                refusing.Add(preset);
            }
        }

        refusing.Order(StringComparer.Ordinal).ShouldBe(
            (string[])
            [
                "blockArc", "circularArrow", "cloudCallout", "curvedDownArrow", "curvedUpArrow", "gear6", "gear9",
                "leftCircularArrow", "leftRightCircularArrow", "leftRightUpArrow", "leftUpArrow", "noSmoking",
                "parallelogram", "pentagon", "quadArrow", "wedgeEllipseCallout",
            ],
            Case.Sensitive);
    }

    [Theory]
    [MemberData(nameof(Presets))]
    public void Every_preset_evaluates_twice_to_identical_coordinates(string preset)
    {
        // FS-00 §3 R4, at this front's own seam: the whole table, twice, compared through the
        // canonical spelling of every coordinate. A run that read the clock, a hash seed or a
        // culture would differ here.
        PresetGeometryTable.TryGet(preset, out PresetGeometryDefinition? definition).ShouldBeTrue();

        string first = Canonical(definition!, 100.0, 50.0);
        string second = Canonical(definition!, 100.0, 50.0);

        second.ShouldBe(first);
    }

    [Fact]
    public void The_whole_table_serialises_identically_across_two_evaluations()
    {
        // The same claim once more over the table as a whole rather than per preset, so an
        // ordering that depended on a dictionary's iteration would be visible: the per-preset
        // theory above cannot see it, because each row builds one preset.
        string first = WholeTable();
        string second = WholeTable();

        second.ShouldBe(first);

        // A floor on the comparison's own substance: an equality between two empty strings would
        // pass the line above.
        first.Length.ShouldBeGreaterThan(60_000, "187 presets' worth of coordinates");
        first.Split('\n').Length.ShouldBe(Fs19Presets.Names.Length - 1, "one line per preset of the asset");
    }

    // ---- the presets whose numbers the FS or the standard states -------------------------

    [Fact]
    public void Rect_at_100_by_50_is_the_box_corners_exactly()
    {
        ImmutableArray<ShapeSubpath> outline = Build("rect", 100.0, 50.0);
        outline.Length.ShouldBe(1);

        ShapeSubpath path = outline[0];
        path.Fill.ShouldBe(GeometryPathFill.Norm, "@fill is absent, and §20.1.9.15 defaults it to norm");
        path.Stroke.ShouldBeTrue("@stroke is absent, and §20.1.9.15 defaults it to true");

        Corners(path.Segments).ShouldBe(
            (double[])[0.0, 0.0, 100.0, 0.0, 100.0, 50.0, 0.0, 50.0],
            "l t r t r b l b, exactly — rect's definition is four lnTo over the built-in edges, so "
            + "no rounding is in the path at all");

        path.Segments[^1].Cmd.ShouldBe('Z');
        path.Segments.Count(static s => s.Cmd == 'L').ShouldBe(
            3,
            "Z draws the closing edge, so the fourth side is not an explicit L (FS-06 §13 rule 4)");
    }

    [Fact]
    public void Ellipse_is_four_arcs_that_stay_within_the_flattening_tolerance_of_the_true_ellipse()
    {
        ImmutableArray<ShapeSubpath> outline = Build("ellipse", 100.0, 50.0);
        outline.Length.ShouldBe(1);

        ImmutableArray<IrPathSeg> path = outline[0].Segments;
        path.Count(static s => s.Cmd == 'C').ShouldBe(
            4,
            "one arcTo of cd4 per quadrant, each a quarter turn and so exactly one cubic");

        // Sampled against the algebraic ellipse. The test's reference is the ellipse equation, not
        // another flattening: ((x − a)/a)² + ((y − b)/b)² = 1 for the box's own semi-axes.
        //
        // What dominates the figure is the FOUR-CUBIC CONSTRUCTION, not the flattening: FS-05 §3.3's
        // k = 4/3·tan(θ/4) leaves a quarter-turn cubic about 2.7e-4 of the radius away from the true
        // arc, and the flattening below is taken ten times finer than the stated tolerance so it
        // contributes almost nothing. So this is a test of FS-19 §2.3 rule 4's arc rule at the box
        // size §2.2's own fixtures use — and it scales: at a semi-axis past about 185 pt the same
        // construction would exceed the tolerance, which is why BezierFlatteningTests measures the
        // chord-vs-curve sagitta separately rather than through a circle.
        const double a = 50.0;
        const double b = 25.0;
        double worst = 0.0;
        foreach (ImmutableArray<(double X, double Y)> run in BezierFlattening.Flatten(path, 0.005))
        {
            foreach ((double x, double y) in run)
            {
                double dx = (x - a) / a;
                double dy = (y - b) / b;

                // The radial error in points: how far the sampled point is from the curve, scaled
                // back through the smaller semi-axis so the figure is a distance and not a ratio.
                worst = Math.Max(worst, Math.Abs(Math.Sqrt((dx * dx) + (dy * dy)) - 1.0) * b);
            }
        }

        // The four-cubic approximation's own error, which is a property of the k = 4/3·tan(θ/4)
        // construction and not of the flattening: about 2.7e-4 of the radius for a quarter turn.
        worst.ShouldBeLessThan(
            BezierFlattening.TolerancePt,
            FormattableString.Invariant(
                $"the arc flattening deviates from the true ellipse by {worst} pt, which has to stay under the stated tolerance"));
    }

    [Fact]
    public void Donut_is_one_path_whose_inner_run_winds_against_its_outer_one()
    {
        ImmutableArray<ShapeSubpath> outline = Build("donut", 100.0, 100.0);

        outline.Length.ShouldBe(
            1,
            "donut is a single a:path — its hole is a second M-delimited run inside it, and the two "
            + "have to reach the fill rule in one operation for the hole to be a hole");

        ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
            BezierFlattening.Flatten(outline[0].Segments, 0.01);
        runs.Length.ShouldBe(2, "an outer ring and an inner one");

        double outer = SignedArea(runs[0]);
        double inner = SignedArea(runs[1]);

        Math.Sign(outer).ShouldNotBe(
            Math.Sign(inner),
            "the two rings wind opposite ways, which is how the definition punches the hole; "
            + $"ShapeOutline.FillRule is {ShapeOutline.FillRule} and honours it");
        Math.Abs(inner).ShouldBeLessThan(Math.Abs(outer), "the hole is inside the ring");
    }

    [Fact]
    public void RoundRect_at_adj_30000_puts_its_corner_radius_where_the_guide_arithmetic_says()
    {
        // roundRect's gdLst: a = pin 0 adj 50000; x1 = */ ss a 100000. At a 200×100 box ss is 100,
        // so adj 30000 gives x1 = 30 and the first arcTo's radii are both 30.
        ImmutableArray<ShapeSubpath> outline =
            Build("roundRect", 200.0, 100.0, new Dictionary<string, double> { ["adj"] = 30_000.0 });

        ImmutableArray<IrPathSeg> path = outline[0].Segments;
        path[0].Cmd.ShouldBe('M');
        path[0].Args[0].ShouldBe(0.0, "the path opens at l");
        path[0].Args[1].ShouldBe(30.0, "and x1 below the top: */ ss a 100000 = 100 × 30000 / 100000");

        // The first arc sweeps cd4 from cd2, so it ends at the top edge, x1 in from the left.
        IrPathSeg firstArc = path[1];
        firstArc.Cmd.ShouldBe('C');
        firstArc.Args[4].ShouldBe(30.0, 1e-12);
        firstArc.Args[5].ShouldBe(0.0, 1e-12);

        // And the adjust is pinned at 50000, so a larger one gives the same shape as the cap.
        string capped = Canonical(Definition("roundRect"), 200.0, 100.0, new Dictionary<string, double> { ["adj"] = 50_000.0 });
        string beyond = Canonical(Definition("roundRect"), 200.0, 100.0, new Dictionary<string, double> { ["adj"] = 90_000.0 });
        beyond.ShouldBe(capped, "a = pin 0 adj 50000 clamps it, per §20.1.9.11's pin");
    }

    [Fact]
    public void RightArrow_honours_both_of_its_adjust_values()
    {
        // rightArrow: adj1 is the shaft's half-thickness as a fraction, adj2 the head's length.
        // Three distinct adjust settings have to give three distinct outlines, or the adjusts are
        // being read past.
        PresetGeometryDefinition definition = Definition("rightArrow");
        definition.AdjustValues.Select(static a => a.Name).ShouldBe((string[])["adj1", "adj2"]);

        string a = Canonical(definition, 100.0, 50.0, new Dictionary<string, double> { ["adj1"] = 20_000.0, ["adj2"] = 30_000.0 });
        string b = Canonical(definition, 100.0, 50.0, new Dictionary<string, double> { ["adj1"] = 80_000.0, ["adj2"] = 30_000.0 });
        string c = Canonical(definition, 100.0, 50.0, new Dictionary<string, double> { ["adj1"] = 20_000.0, ["adj2"] = 90_000.0 });

        b.ShouldNotBe(a, "adj1 moves the shaft");
        c.ShouldNotBe(a, "adj2 moves the head");
        c.ShouldNotBe(b);

        // And the arrow still spans its box: the tip reaches r and the shaft starts at l.
        ImmutableArray<ShapeSubpath> outline = Build("rightArrow", 100.0, 50.0);
        PathBounds.TryMeasure(outline, out IrRect bounds).ShouldBeTrue();
        bounds.X.ShouldBe(0.0, 1e-9);
        bounds.W.ShouldBe(100.0, 1e-9);
        bounds.H.ShouldBe(50.0, 1e-9);
    }

    [Fact]
    public void Star5_is_symmetric_about_its_vertical_centre_line()
    {
        // A five-pointed star has one mirror axis and it is the vertical one, so the multiset of
        // x-offsets from the centre has to be symmetric while the y-offsets are not.
        ImmutableArray<ShapeSubpath> outline = Build("star5", 100.0, 100.0);
        ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
            BezierFlattening.Flatten(outline[0].Segments, 0.01);
        runs.Length.ShouldBe(1);

        List<double> offsets = [.. runs[0].Select(static p => p.X - 50.0)];
        offsets.Count.ShouldBe(10, "ten vertices: five points and five valleys");

        foreach (double offset in offsets)
        {
            offsets.ShouldContain(
                candidate => Math.Abs(candidate + offset) < 1e-9,
                $"every vertex at x = 50 + {offset.ToString("R", CultureInfo.InvariantCulture)} "
                + "needs its mirror at 50 − the same");
        }

        // Not symmetric the other way, or the assertion above would hold of a circle.
        offsets.ShouldContain(static candidate => Math.Abs(candidate) > 1e-9);
        runs[0].Select(static p => p.Y).Distinct().Count().ShouldBeGreaterThan(2);
    }

    // ---- FS-19 §2.3 rule 7's refusals ---------------------------------------------------

    [Fact]
    public void An_undefined_guide_refuses_the_shape_without_throwing()
    {
        PresetGeometryDefinition definition = Custom(
            guides: [new GeometryGuide("x", "*/ nosuchguide 1 2")],
            commands: [Move("x", "t"), Line("r", "b")]);

        Should.NotThrow(() => ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out _, out _));

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeFalse();
        outline.ShouldBeEmpty("nothing is drawn in the outline (FS-19 §2.3 rule 7)");
        refusal!.Kind.ShouldBe(GeometryRefusalKind.UndefinedGuide);
        refusal.Detail.ShouldContain("nosuchguide");
        refusal.Detail.ShouldContain("references the undefined guide");
    }

    [Theory]
    [InlineData("*/ 1 1 0", nameof(GeometryRefusalKind.DivisionByZero))]
    [InlineData("+/ 1 1 0", nameof(GeometryRefusalKind.DivisionByZero))]
    [InlineData("sqrt -1", nameof(GeometryRefusalKind.NegativeSquareRoot))]
    [InlineData("tan 1 5400000", nameof(GeometryRefusalKind.NonFiniteResult))]
    [InlineData("at2 0 0", nameof(GeometryRefusalKind.NonFiniteResult))]
    [InlineData("nosuchop 1 2 3", nameof(GeometryRefusalKind.MalformedFormula))]
    [InlineData("pin 1 2", nameof(GeometryRefusalKind.MalformedFormula))]
    public void Each_of_rule_7s_cases_yields_its_typed_refusal(string formula, string expected)
    {
        // The expectation arrives as a name rather than as the enum, because GeometryRefusalKind is
        // internal and an xUnit theory method has to be public. `nameof` keeps it typed where it
        // matters: a renamed member is a compile error in the attribute, not a silent miss.
        PresetGeometryDefinition definition = Custom(
            guides: [new GeometryGuide("g", formula)],
            commands: [Move("g", "t"), Line("r", "b")]);

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeFalse(formula);
        outline.ShouldBeEmpty();
        refusal!.Kind.ShouldBe(Enum.Parse<GeometryRefusalKind>(expected), formula);
    }

    [Fact]
    public void A_guide_that_references_a_later_one_refuses_rather_than_being_solved_for()
    {
        // §20.1.9.11: "it is not possible to specify a guide that uses another guides result when
        // that guide has not yet been calculated". A second pass would draw a shape the standard
        // says cannot be drawn.
        PresetGeometryDefinition definition = Custom(
            guides: [new GeometryGuide("early", "val later"), new GeometryGuide("later", "val 5")],
            commands: [Move("early", "t"), Line("r", "b")]);

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out _, out GeometryRefusal? refusal)
            .ShouldBeFalse();
        refusal!.Kind.ShouldBe(GeometryRefusalKind.UndefinedGuide);
    }

    [Fact]
    public void A_preset_outside_the_table_is_a_miss_and_not_a_refusal()
    {
        // FS-19 §2.1's second arm.
        ShapeOutline.TryBuildPreset("noSuchShape", 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeFalse();
        outline.ShouldBeEmpty();
        refusal.ShouldBeNull(
            "the honest flag is the specified behaviour there, not an evaluation failure — the "
            + "painter records F-LAY-shape-geometry-other with W4201 and the preset named");
    }

    [Fact]
    public void A_path_that_draws_nothing_yields_no_subpath()
    {
        PresetGeometryDefinition definition = Custom(
            guides: [],
            commands: [Move("l", "t")]);

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();
        outline.ShouldBeEmpty("a bare moveTo establishes a current point and draws no ink");
    }

    [Fact]
    public void A_path_with_no_commands_yields_no_subpath_and_is_not_a_refusal()
    {
        // §20.1.9.15's fragment gives CT_Path2D an xsd:choice with minOccurs="0", so `<a:path/>` is
        // markup a conformant producer can write. It draws nothing, which is the bare moveTo's own
        // outcome — and not a refusal, because there is nothing in it this module cannot walk.
        PresetGeometryDefinition definition = Custom(guides: [], commands: []);

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeTrue();
        outline.ShouldBeEmpty();
        refusal.ShouldBeNull();
    }

    [Fact]
    public void A_moveTo_and_a_close_enclose_nothing_so_they_yield_no_subpath_either()
    {
        // A Z is not ink of its own: it draws the closing edge of a run, and a run of one point has
        // no edge to close. An IR op over M,Z would be a fill of nothing and a stroke of nothing.
        PresetGeometryDefinition definition = Custom(guides: [], commands: [Move("l", "t"), Close()]);

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();
        outline.ShouldBeEmpty();
    }

    /// <summary>
    /// A line behind a <c>close</c> is a run of its own, and it begins where the closed run began: the bar beside the
    /// text of an accent callout, and the same in a geometry of the file's own.
    /// </summary>
    [Fact]
    public void A_line_after_a_close_begins_where_the_closed_run_began()
    {
        IrPathSeg[] bar = [.. Build("accentCallout1", 100.0, 50.0)[1].Segments];
        bar.Select(static segment => segment.Cmd).ShouldBe(['M', 'Z', 'M', 'L']);
        bar[2].Args.ShouldBe(bar[0].Args);

        PresetGeometryDefinition definition = Custom(
            guides: [], commands: [Move("hc", "t"), Line("r", "b"), Line("l", "b"), Close(), Line("l", "t")]);
        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out _).ShouldBeTrue();
        IrPathSeg behind = outline.ShouldHaveSingleItem().Segments[4];
        behind.Cmd.ShouldBe('M');
        behind.Args.ShouldBe([5.0, 0.0]);
    }

    [Theory]
    [InlineData("5", "5", "0", "0", "a zero sweep")]
    [InlineData("0", "0", "0", "5400000", "both radii zero")]
    public void A_degenerate_arc_draws_nothing_so_the_path_it_is_alone_in_yields_no_subpath(
        string wr,
        string hr,
        string start,
        string sweep,
        string why)
    {
        // The two shapes TryArc correctly appends nothing for. Neither is reachable from a preset at
        // any swept adjust value — the arc family rewrites a zero sweep to a full turn through
        // `?: sw11 sw11 sw12` — but a custGeom states one outright, and a custGeom is what RE-1162
        // phase 4a reads. Before RE-1239's review the arc set `drew` unconditionally and this
        // yielded a subpath holding a single M.
        PresetGeometryDefinition definition = Custom(
            guides: [],
            commands: [Move("hc", "vc"), Arc(wr, hr, start, sweep)]);

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeTrue(refusal?.Detail);
        outline.ShouldBeEmpty(why);
    }

    [Fact]
    public void The_custGeom_seam_screens_nothing_and_leaves_every_path_shape_to_the_walk()
    {
        // The disposition RE-1239's review settled, and the reason FS-19 §2.3 rule 7 now names the
        // malformed-path cases: an a:pathLst is the file's own content, so a shape this module
        // cannot walk is a refusal the painter reports and not an exception a hostile file reaches
        // at will (FS-12 §4). ToDefinition is a carrier, not a validator.
        Should.NotThrow(() => Custom(guides: [], commands: []));
        Should.NotThrow(() => Custom(guides: [], commands: [Line("r", "b")]));
        Should.NotThrow(() => Custom(
            guides: [],
            commands: [new GeometryPathCommand(GeometryCommand.LnTo, ["r"])]));
    }

    [Fact]
    public void A_path_whose_first_command_is_not_a_moveTo_refuses_the_shape()
    {
        // FS-19 OPEN-33. The markup admits it — CT_Path2D's choice is unordered and repeating — and
        // §20.1.9.14 gives the path no current point, so the shape refuses rather than starting
        // from an origin no text in front of this engine states.
        PresetGeometryDefinition definition = Custom(guides: [], commands: [Line("r", "b"), Close()]);

        Should.NotThrow(() => ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out _, out _));

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeFalse();
        outline.ShouldBeEmpty("a refusal drops the whole outline (FS-19 §2.3 rule 7)");
        refusal!.Kind.ShouldBe(GeometryRefusalKind.MalformedPath);
        refusal.Detail.ShouldContain("moveTo");
        refusal.Detail.ShouldContain("no current point until a moveTo");
    }

    [Theory]
    [InlineData(nameof(GeometryCommand.LnTo), "r", 1, 2)]
    [InlineData(nameof(GeometryCommand.CubicBezTo), "0 0 1 1", 4, 6)]
    [InlineData(nameof(GeometryCommand.ArcTo), "1 1 0", 3, 4)]
    [InlineData(nameof(GeometryCommand.Close), "0", 1, 0)]
    public void A_command_carrying_the_wrong_number_of_arguments_refuses_the_shape(
        string command,
        string args,
        int given,
        int admitted)
    {
        // Schema-valid markup cannot carry one — CT_Path2DLineTo declares exactly one a:pt,
        // CT_Path2DCubicBezierTo three, CT_Path2DArcTo four required attributes — but an invalid
        // file can, and nothing obliges the reader in front of this module to validate. Same rule 7
        // disposition, for the same FS-12 §4 reason. The command arrives as a name because
        // GeometryCommand is internal and a theory method has to be public.
        PresetGeometryDefinition definition = Custom(
            guides: [],
            commands:
            [
                Move("l", "t"),
                new GeometryPathCommand(
                    Enum.Parse<GeometryCommand>(command),
                    [.. args.Split(' ', StringSplitOptions.RemoveEmptyEntries)]),
            ]);

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeFalse(command);
        outline.ShouldBeEmpty();
        refusal!.Kind.ShouldBe(GeometryRefusalKind.MalformedPath);
        refusal.Detail.ShouldContain(given.ToString(CultureInfo.InvariantCulture));
        refusal.Detail.ShouldContain(admitted.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_command_outside_the_six_refuses_rather_than_throwing_on_its_arity()
    {
        // GeometryPathCommand.Arity throws ArgumentOutOfRangeException for a value outside the enum,
        // so the walk screens the command before asking for its arity. Nothing in the markup
        // produces this — it is the caller's, and it still leaves by rule 7's door rather than by
        // an unwind.
        PresetGeometryDefinition definition = Custom(
            guides: [],
            commands: [Move("l", "t"), new GeometryPathCommand((GeometryCommand)99, [])]);

        Should.NotThrow(() => ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out _, out _));

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeFalse();
        outline.ShouldBeEmpty();
        refusal!.Kind.ShouldBe(GeometryRefusalKind.MalformedPath);
    }

    /// <summary>
    /// FS-19 §10.1: every preset has an outline without a height and without a width, on the side that is left
    /// and as long as in a square on it. The numbers are Excel's, on 40 pt.
    /// </summary>
    [Fact]
    public void A_preset_without_a_height_or_a_width_is_the_outline_of_a_square_pressed_flat()
    {
        foreach (string name in PresetGeometryTable.Asset.Presets.Select(static preset => preset.Name))
        {
            // A callout without a border stands wholly beside its box.
            IrRect level = Extent(name, 40.0, 0.0, reach: 40.0);
            IrRect upright = Extent(name, 0.0, 40.0, reach: 40.0);
            (level.Y, level.H, upright.X, upright.W).ShouldBe((0.0, 0.0, 0.0, 0.0), name);
            (level.W > 0.0 && upright.H > 0.0).ShouldBeTrue(name);
        }

        Flat("rightArrow").ShouldBe((0.0, 40.0));
        Flat("hexagon").ShouldBe((0.0, 40.0));
        Flat("arc").ShouldBe((20.0, 40.0));
        Flat("chord").ShouldBe((0.0, 34.1));
        Flat("mathMultiply").ShouldBe((6.3, 33.7));
        Flat("mathDivide").ShouldBe((5.3, 34.7));

        static (double, double) Flat(string name)
        {
            IrRect extent = Extent(name, 40.0, 0.0);
            return (Math.Round(extent.X, 1), Math.Round(extent.X + extent.W, 1));
        }

        static IrRect Extent(string name, double width, double height, double reach = 0.0)
        {
            ShapeOutline.TryBuildPreset(name, width, height, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
                .ShouldBeTrue(name + ": " + refusal?.Detail);
            double[] xs = [.. Points(outline, 0, reach)];
            double[] ys = [.. Points(outline, 1, reach)];
            return new IrRect(xs.Min(), ys.Min(), xs.Max() - xs.Min(), ys.Max() - ys.Min());
        }

        static IEnumerable<double> Points(ImmutableArray<ShapeSubpath> outline, int axis, double reach) => outline
            .Where(static subpath => subpath.Stroke)
            .SelectMany(static subpath => subpath.Segments)
            .SelectMany(segment => segment.Args.Where((_, at) => at % 2 == axis))
            // Pressed flat, a curve still turns within its control points and not at them.
            .Select(value => Math.Clamp(value, -reach, 40.0 + reach));
    }

    /// <summary>
    /// FS-19 §10.1: a level line drawn by hand, in the words Office writes it in: the guides of its connection
    /// sites divide by the height that its path does not have, and Excel draws the line.
    /// </summary>
    [Fact]
    public void A_level_freeform_is_drawn_although_its_guides_divide_by_its_height()
    {
        PresetGeometryDefinition definition = Custom(
            guides: [new GeometryGuide("x1", "*/ 635000 w 1270000"), new GeometryGuide("y1", "*/ 0 h 0")],
            commands: [Move("0", "0"), Line("635000", "0")],
            width: 1_270_000,
            height: 0);

        ShapeOutline.TryBuild(definition, 100.0, 0.0, null, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeTrue(refusal?.Detail);
        outline.ShouldHaveSingleItem().Segments[1].Args.ShouldBe((double[])[50.0, 0.0]);

        // With a height of its own the shape divides by nothing that is gone, and the guide refuses as before.
        ShapeOutline.TryBuild(definition, 100.0, 10.0, null, out _, out refusal).ShouldBeFalse();
        refusal.ShouldNotBeNull().Kind.ShouldBe(GeometryRefusalKind.DivisionByZero);
    }

    /// <summary>
    /// FS-19 §10.1: the text of a frame without a height stands where the guides of the frame itself put it, a
    /// quotient over nought taken as nought. Excel's numbers, on 100 pt.
    /// </summary>
    [Theory]
    [InlineData("ellipse", 14.6)]
    [InlineData("hexagon", 8.3)]
    [InlineData("leftBrace", 64.6)]
    [InlineData("mathMultiply", 24.0)]
    [InlineData("octagon", 0.0)]
    [InlineData("roundRect", 0.0)]
    [InlineData("triangle", 25.0)]
    public void The_text_of_a_frame_without_a_height_begins_where_excel_begins_it(string name, double left)
    {
        ShapeOutline.TryTextRect(Definition(name), 100.0, 0.0, null, out IrRect rect, out GeometryRefusal? refusal)
            .ShouldBeTrue(refusal?.Detail);
        rect.X.ShouldBe(left, 0.1);
    }

    [Fact]
    public void A_box_with_a_zero_side_evaluates_and_a_negative_one_refuses()
    {
        // FS-19 §2.3 rule 7's box arm and OPEN-34. ST_PositiveCoordinate admits 0, so a zero-extent
        // frame is a shape a file can state: every length guide collapses to zero and the outline is
        // a degenerate figure whose points coincide. Refusing it would report `unsupported` for a
        // shape whose own extent says it shows nothing. A negative side is not a rectangle at all.
        ShapeOutline.TryBuildPreset("rect", 0.0, 0.0, null, out ImmutableArray<ShapeSubpath> collapsed, out GeometryRefusal? refusal)
            .ShouldBeTrue(refusal?.Detail);
        collapsed.ShouldNotBeEmpty();
        foreach (double arg in collapsed.SelectMany(static subpath => subpath.Segments).SelectMany(static segment => segment.Args))
        {
            arg.ShouldBe(0.0);
        }

        ShapeOutline.TryBuildPreset("rect", -1.0, 10.0, null, out ImmutableArray<ShapeSubpath> outline, out refusal)
            .ShouldBeFalse();
        outline.ShouldBeEmpty();
        refusal!.Kind.ShouldBe(GeometryRefusalKind.DegenerateBox);
        refusal.Detail.ShouldContain("negative");
    }

    [Fact]
    public void QuadBezTo_is_raised_by_the_exact_identity_FS_19_2_3_rule_5_states()
    {
        // P0 = (0,0), P1 = (6,9), P2 = (12,0) — chosen so every expected control coordinate is a
        // whole number and the identity is checkable by eye: C1 = P0 + ⅔(P1 − P0) = (4, 6),
        // C2 = P2 + ⅔(P1 − P2) = (8, 6).
        PresetGeometryDefinition definition = Custom(
            guides: [],
            commands:
            [
                Move("0", "0"),
                new GeometryPathCommand(GeometryCommand.QuadBezTo, ["6", "9", "12", "0"]),
            ],
            width: 100,
            height: 100);

        ShapeOutline.TryBuild(definition, 100.0, 100.0, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();

        IrPathSeg raised = outline[0].Segments[1];
        raised.Cmd.ShouldBe('C');
        raised.Args.ShouldBe((double[])[4.0, 6.0, 8.0, 6.0, 12.0, 0.0]);
    }

    /// <summary>
    /// FS-19 §2.3 rule 3's two spaces, over a box of 100 × 50 points, which is 1270000 × 635000 EMU. Each row is
    /// a freeform that Excel printed so (2026-12-31).
    /// </summary>
    /// <param name="width">The path's <c>@w</c>, 0 for none.</param>
    /// <param name="height">The path's <c>@h</c>, 0 for none.</param>
    /// <param name="x">The x of the far corner, a literal or a guide.</param>
    /// <param name="y">Its y.</param>
    /// <param name="right">Where the corner stands, in points.</param>
    /// <param name="bottom">Where it stands, in points.</param>
    [Theory]
    [InlineData(21_600, 21_600, "21600", "21600", 100.0, 50.0)]
    [InlineData(0, 0, "635000", "317500", 50.0, 25.0)]
    [InlineData(0, 0, "r", "b", 100.0, 50.0)]
    [InlineData(0, 0, "half", "literal", 50.0, 10.0)]
    [InlineData(21_600, 0, "21600", "317500", 100.0, 25.0)]
    [InlineData(635_000, 317_500, "r", "b", 200.0, 100.0)]
    public void A_path_is_read_in_its_own_grid_or_in_the_emu_of_its_shape(
        int width, int height, string x, string y, double right, double bottom)
    {
        PresetGeometryDefinition definition = Custom(
            guides: [new GeometryGuide("half", "*/ w 1 2"), new GeometryGuide("literal", "val 127000")],
            commands: [Move("0", "0"), Line(x, "0"), Line(x, y), Close()],
            width,
            height);

        ShapeOutline.TryBuild(definition, 100.0, 50.0, null, out ImmutableArray<ShapeSubpath> outline, out _).ShouldBeTrue();
        Corners(outline[0].Segments).ShouldBe((double[])[0.0, 0.0, right, 0.0, right, bottom], 1e-9);
    }

    /// <summary>The text rectangle of a freeform counts in the same EMU, guides and literals side by side.</summary>
    [Fact]
    public void A_freeform_states_its_text_rectangle_in_emu()
    {
        PresetGeometryDefinition definition = CustomGeometry.ToDefinition(
            [], [], new GeometryTextRect("127000", "63500", "r", "317500"), [new GeometryPath(0, 0, GeometryPathFill.Norm, Stroke: true, ExtrusionOk: false, [])]);

        ShapeOutline.TryTextRect(definition, 100.0, 50.0, null, out IrRect rect, out _).ShouldBeTrue();
        rect.ShouldBe(new IrRect(10.0, 5.0, 90.0, 20.0));
    }

    [Fact]
    public void An_adjust_name_the_definition_does_not_declare_is_ignored()
    {
        // FS-19 §2.3 rule 2's second half, stated as a negative and therefore worth a test: an
        // override for a name the preset never declared must not become a value, and above all
        // must not shadow a built-in.
        PresetGeometryDefinition definition = Definition("rect");
        definition.AdjustValues.ShouldBeEmpty("rect declares no adjust at all");

        string plain = Canonical(definition, 100.0, 50.0);
        string meddled = Canonical(
            definition,
            100.0,
            50.0,
            new Dictionary<string, double> { ["adj"] = 1.0, ["r"] = 7.0, ["hc"] = -3.0 });

        meddled.ShouldBe(plain);
    }

    [Fact]
    public void The_text_rectangle_is_the_guide_expressions_evaluated_in_the_shape_space()
    {
        // rect's own a:rect is l t r b, so at a 100×50 box it is the whole box.
        ShapeOutline.TryTextRect(Definition("rect"), 100.0, 50.0, null, out IrRect box, out GeometryRefusal? refusal)
            .ShouldBeTrue();
        refusal.ShouldBeNull();
        box.ShouldBe(new IrRect(0.0, 0.0, 100.0, 50.0));

        // roundRect insets it to the rounded corners' inner square: il = */ x1 29289 100000.
        ShapeOutline.TryTextRect(
            Definition("roundRect"),
            200.0,
            100.0,
            new Dictionary<string, double> { ["adj"] = 30_000.0 },
            out IrRect inset,
            out _).ShouldBeTrue();
        inset.X.ShouldBe(30.0 * 29_289.0 / 100_000.0, 1e-12);
        inset.W.ShouldBe(200.0 - (2.0 * 30.0 * 29_289.0 / 100_000.0), 1e-12);

        // And a preset that states none has the empty one at its corner (FS-19 §7.1, measured).
        ShapeOutline.TryTextRect(Definition("line"), 100.0, 50.0, null, out IrRect empty, out GeometryRefusal? none)
            .ShouldBeTrue();
        none.ShouldBeNull();
        empty.ShouldBe(new IrRect(0.0, 0.0, 0.0, 0.0));
    }

    [Theory]
    [InlineData("far", "t", "r", "b")]
    [InlineData("l", "far", "r", "b")]
    [InlineData("l", "t", "far", "b")]
    [InlineData("l", "t", "r", "far")]
    [InlineData("nobody", "t", "r", "b")]
    public void A_text_rectangle_out_of_reach_or_of_no_known_guide_is_refused(
        string left, string top, string right, string bottom)
    {
        // The guide itself is a finite number: 100 × 10^18 × 10^18.
        PresetGeometryDefinition definition = CustomGeometry.ToDefinition(
            [],
            [new GeometryGuide("near", "*/ w 1000000000000000000 1"), new GeometryGuide("far", "*/ near 1000000000000000000 1")],
            new GeometryTextRect(left, top, right, bottom),
            []);

        ShapeOutline.TryTextRect(definition, 100.0, 50.0, null, out _, out GeometryRefusal? refusal).ShouldBeFalse();

        refusal.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(5_400_000.0, 1)]
    [InlineData(-5_400_000.0, 1)]
    [InlineData(5_400_001.0, 2)]
    [InlineData(10_800_000.0, 2)]
    [InlineData(21_600_000.0, 4)]
    [InlineData(-21_600_000.0, 4)]
    [InlineData(60_000.0, 1)]
    public void An_arc_is_flattened_into_pieces_of_at_most_a_quarter_turn(double sweep, int expected)
        => ShapeOutline.PieceCount(sweep).ShouldBe(expected);

    [Fact]
    public void An_arc_sweep_outside_ST_Angles_own_range_refuses_rather_than_narrowing()
    {
        PresetGeometryDefinition definition = Custom(
            guides: [new GeometryGuide("huge", "val 999999999999")],
            commands: [Move("l", "t"), Arc("ssd2", "ssd2", "0", "huge")]);

        ShapeOutline.TryBuild(definition, 10.0, 10.0, null, out _, out GeometryRefusal? refusal)
            .ShouldBeFalse();
        refusal!.Detail.ShouldContain("xsd:int");
    }

    // ---- helpers -------------------------------------------------------------------------

    /// <summary>Holds an outline to FS-08 §3.1 through the IR's own validator.</summary>
    private static void AssertValidIr(ImmutableArray<ShapeSubpath> outline, string where)
    {
        foreach (ShapeSubpath subpath in outline)
        {
            // FS-08 §3.1's grammar, proved by the IR's own validator over the smallest valid
            // document that can carry the path, rather than by a second opinion about the same
            // rules. A fill op rather than a stroke one because fillPath is the op with a fill
            // rule, which is the member ShapeOutline.FillRule feeds.
            IrProbe.Validate(new IrFillPathOp([.. subpath.Segments], 0xFF000000u, ShapeOutline.FillRule))
                .Select(static error => error.ToString())
                .ShouldBeEmpty(where);

            foreach (IrPathSeg segment in subpath.Segments)
            {
                foreach (double arg in segment.Args)
                {
                    double.IsFinite(arg).ShouldBeTrue($"{where}: '{segment.Cmd}' carries {arg}");
                }
            }
        }
    }

    private static PresetGeometryDefinition Definition(string preset)
    {
        PresetGeometryTable.TryGet(preset, out PresetGeometryDefinition? definition).ShouldBeTrue(preset);
        return definition!;
    }

    private static ImmutableArray<ShapeSubpath> Build(
        string preset,
        double w,
        double h,
        IReadOnlyDictionary<string, double>? adjusts = null)
    {
        ShapeOutline.TryBuildPreset(preset, w, h, adjusts, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeTrue($"{preset} refused: {refusal?.Detail}");
        return outline;
    }

    private static GeometryPathCommand Move(string x, string y) =>
        new(GeometryCommand.MoveTo, [x, y]);

    private static GeometryPathCommand Line(string x, string y) =>
        new(GeometryCommand.LnTo, [x, y]);

    private static GeometryPathCommand Close() =>
        new(GeometryCommand.Close, []);

    private static GeometryPathCommand Arc(string wr, string hr, string start, string sweep) =>
        new(GeometryCommand.ArcTo, [wr, hr, start, sweep]);

    private static PresetGeometryDefinition Custom(
        ImmutableArray<GeometryGuide> guides,
        ImmutableArray<GeometryPathCommand> commands,
        int width = 0,
        int height = 0)
        => CustomGeometry.ToDefinition(
            [],
            guides,
            null,
            [new GeometryPath(width, height, GeometryPathFill.Norm, Stroke: true, ExtrusionOk: false, commands)]);

    /// <summary>
    /// Every adjust configuration the extreme sweep visits: each end of the hundred-thousandth
    /// domain, and each end of <c>ST_Angle</c>'s, applied to all of a preset's adjusts at once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A preset's adjusts are <c>ST_AdjCoordinate</c>, whose value a <c>pin</c> guide in the
    /// definition is what clamps — so the extremes worth reaching are the ends of what a file may
    /// <em>state</em>, not the ends of what the pin admits: a preset with no pin has to survive the
    /// raw value all the same. Zero and the hundred-thousandth ends cover the fractional adjusts,
    /// and <c>ST_Angle</c>'s ends the few that are angles rather than fractions (<c>arc</c>,
    /// <c>pie</c>, <c>blockArc</c>).
    /// </para>
    /// <para>
    /// All of a preset's adjusts move together rather than one at a time. That is what makes
    /// <c>pin a b c</c> with both bounds derived reachable, and it is why nine of the presets refuse
    /// here at all — a single adjust at an end usually leaves the others holding the chain up.
    /// </para>
    /// </remarks>
    private static IEnumerable<IReadOnlyDictionary<string, double>> AdjustExtremes(
        PresetGeometryDefinition definition)
    {
        if (definition.AdjustValues.IsDefaultOrEmpty)
        {
            yield break;
        }

        foreach (double extreme in (double[])[0.0, -100_000.0, 100_000.0, 21_599_999.0, -21_600_000.0])
        {
            Dictionary<string, double> all = new(StringComparer.Ordinal);
            foreach (GeometryGuide adjust in definition.AdjustValues)
            {
                all[adjust.Name] = extreme;
            }

            yield return all;
        }
    }

    private static string Describe(
        string preset,
        double w,
        double h,
        IReadOnlyDictionary<string, double>? adjusts,
        GeometryRefusal? refusal)
    {
        string set = adjusts is null
            ? "defaults"
            : string.Join(
                ",",
                adjusts.OrderBy(static kv => kv.Key, StringComparer.Ordinal)
                    .Select(static kv => $"{kv.Key}={kv.Value.ToString("R", CultureInfo.InvariantCulture)}"));

        return FormattableString.Invariant($"{preset} at {w}×{h} pt, adjusts {set}")
            + (refusal is null ? string.Empty : $" — refused: {refusal.Detail}");
    }

    /// <summary>One preset's whole outline as text, for the determinism comparisons.</summary>
    private static string Canonical(
        PresetGeometryDefinition definition,
        double w,
        double h,
        IReadOnlyDictionary<string, double>? adjusts = null)
    {
        ShapeOutline.TryBuild(definition, w, h, adjusts, out ImmutableArray<ShapeSubpath> outline, out GeometryRefusal? refusal)
            .ShouldBeTrue(refusal?.Detail);

        return string.Join(
            "|",
            outline.Select(static subpath => FormattableString.Invariant(
                $"{subpath.Fill}/{subpath.Stroke}:")
                + string.Join(
                    " ",
                    subpath.Segments.Select(static segment =>
                        segment.Cmd + string.Concat(
                            segment.Args.Select(static arg =>
                                " " + arg.ToString("R", CultureInfo.InvariantCulture)))))));
    }

    private static string WholeTable() => string.Join(
        "\n",
        PresetGeometryTable.Asset.Presets.Select(static definition =>
            definition.Name + "=" + Canonical(definition, 100.0, 50.0)));

    /// <summary>The x,y pairs of a path's <c>M</c> and <c>L</c> segments, flattened.</summary>
    private static double[] Corners(ImmutableArray<IrPathSeg> segments) =>
        [.. segments.Where(static s => s.Cmd is 'M' or 'L').SelectMany(static s => s.Args)];

    /// <summary>Twice the signed area of a closed polyline — the shoelace sum. Sign is the winding.</summary>
    private static double SignedArea(ImmutableArray<(double X, double Y)> run)
    {
        double sum = 0.0;
        for (int i = 0; i < run.Length; i++)
        {
            (double x0, double y0) = run[i];
            (double x1, double y1) = run[(i + 1) % run.Length];
            sum += (x0 * y1) - (x1 * y0);
        }

        return sum;
    }
}
