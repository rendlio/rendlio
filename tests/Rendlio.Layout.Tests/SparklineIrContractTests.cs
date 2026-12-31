using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §9's ops against the gate they will actually meet — <see cref="IrValidator"/> — and the
/// argument contracts the §9.4 types state in their doc comments.
/// </summary>
/// <remarks>
/// <para><b>Why this suite exists separately from <see cref="SparklineFixtureTests"/>.</b> That one
/// asserts the geometry §9.4 states: a coordinate at a time, against a measurement. It would stay
/// green on an op list the emitter refuses whole — a NaN vertex, a negative side, a zero stroke
/// width — because no case there reads an op it did not go looking for. Three of §9.4's guards are
/// justified in their own comments by what <see cref="IrValidator"/> would otherwise reject
/// (<c>SparklinePlot.Weight</c>'s fallback, <c>SparklineBox.PlotArea</c>'s floor at zero,
/// <c>ColumnSpan</c>'s clamp), and until this file none of the three was checked against it. A
/// guard whose stated purpose is never exercised is a guard nobody would notice the removal
/// of.</para>
/// <para><b>The inputs are the committed workbooks plus the degenerate boxes FS-03 can hand a
/// sparkline.</b> §9.4 is stated for a cell interior and states no minimum for one, so the cases
/// below take the interior to and past zero: a hidden row, a zero-width column and a cell smaller
/// than the two insets are all rectangles FS-03 §8.1 produces, and layer 4's wiring will hand them
/// over as they are.</para>
/// </remarks>
public sealed class SparklineIrContractTests
{
    [Theory]
    [InlineData(CfFixtureNames.SparklineLine)]
    [InlineData(CfFixtureNames.SparklineColumn)]
    [InlineData(CfFixtureNames.SparklineWinLoss)]
    [InlineData(CfFixtureNames.SparklineAxes)]
    [InlineData(CfFixtureNames.SparklineUnsupported)]
    public void Every_op_a_committed_fixture_draws_satisfies_the_ir_validator(string fixture)
    {
        // FS-08 §7's gate, over the real workbooks rather than over a hand-built group: the five
        // fixtures between them carry all three types, both sign cases, the exact zero, the gap and
        // span arms, the marker ladder and every kind of axis.
        IReadOnlyList<(string Host, IReadOnlyList<IrOp> Ops)> drawn = SparklineProbe.Drawn(fixture);
        drawn.ShouldNotBeEmpty();

        foreach ((string host, IReadOnlyList<IrOp> ops) in drawn)
        {
            IReadOnlyList<IrValidationError> errors = IrProbe.Validate(ops);
            errors.ShouldBeEmpty($"{fixture} {host}: {string.Join("; ", errors)}");
        }
    }

    [Theory]
    [InlineData(CfFixtureNames.SparklineLine)]
    [InlineData(CfFixtureNames.SparklineColumn)]
    [InlineData(CfFixtureNames.SparklineWinLoss)]
    public void Every_mark_a_committed_fixture_draws_stays_inside_its_own_plot_area(string fixture)
    {
        // §9.4's marks are stated inside the plot area, and IrValidator does not check containment —
        // a rectangle 40 pt below its cell is well-formed IR and the wrong drawing. The clamp in
        // `ColumnSpan` is the guard whose comment says it "keeps the ops inside the box"; nothing
        // measured that until here.
        IrRect plot = SparklineBox.PlotArea(SparklineProbe.Box);

        foreach ((string host, IReadOnlyList<IrOp> ops) in SparklineProbe.Drawn(fixture))
        {
            foreach (IrOp op in ops)
            {
                switch (op)
                {
                    case IrFillRectOp fill:
                        Inside(fill.Rect.X, plot.X, plot.X + plot.W, 0d, host);
                        Inside(fill.Rect.X + fill.Rect.W, plot.X, plot.X + plot.W, 0d, host);
                        Inside(fill.Rect.Y, plot.Y, plot.Y + plot.H, 0d, host);
                        Inside(fill.Rect.Y + fill.Rect.H, plot.Y, plot.Y + plot.H, 0d, host);
                        break;

                    // A marker is centred ON its vertex, so half of it hangs over a vertex at the
                    // plot's edge (§9.5). The allowance is exactly that half.
                    case IrFillPathOp marker:
                        double half = (marker.Path[1].Args[0] - marker.Path[3].Args[0]) / 2d;
                        Inside(marker.Path[0].Args[0], plot.X, plot.X + plot.W, 0d, host);
                        Inside(marker.Path[0].Args[1], plot.Y, plot.Y + plot.H, half, host);
                        break;

                    case IrSaveOp or IrRestoreOp or IrClipRectOp:
                        break;

                    case IrStrokePathOp stroke:
                        foreach (IrPathSeg segment in stroke.Path)
                        {
                            Inside(segment.Args[0], plot.X, plot.X + plot.W, 0d, host);
                            Inside(segment.Args[1], plot.Y, plot.Y + plot.H, 0d, host);
                        }

                        break;

                    case IrLineOp line:
                        Inside(line.X1, plot.X, plot.X + plot.W, 0d, host);
                        Inside(line.X2, plot.X, plot.X + plot.W, 0d, host);
                        Inside(line.Y1, plot.Y, plot.Y + plot.H, 0d, host);
                        Inside(line.Y2, plot.Y, plot.Y + plot.H, 0d, host);
                        break;

                    default:
                        throw new Xunit.Sdk.XunitException(
                            $"{host}: FS-04 §9.7 has no place for a {op.GetType().Name}.");
                }
            }
        }
    }

    [Theory]
    [InlineData(0d, 0d)]
    [InlineData(1d, 50d)]
    [InlineData(100d, 1d)]
    [InlineData(1.43d, 2.87d)]
    [InlineData(0.001d, 0.001d)]
    public void A_cell_interior_smaller_than_the_insets_draws_valid_ops_or_none(double width, double height)
    {
        // FS-03 hands over whatever the grid resolved, and §9.4 states no smallest cell. A zero-width
        // column and a hidden row are both ordinary. `PlotArea`'s floor at zero is
        // what keeps this from becoming an IrRect the validator refuses — the remark on it says so,
        // and this is the case that reads it.
        var box = new IrRect(10d, 20d, width, height);

        SparklineBox.PlotArea(box).W.ShouldBeGreaterThanOrEqualTo(0d);
        SparklineBox.PlotArea(box).H.ShouldBeGreaterThanOrEqualTo(0d);

        foreach (SparklineType type in Enum.GetValues<SparklineType>())
        {
            IReadOnlyList<IrOp> ops = SparklineProbe.Build(
                SparklineProbe.Group(type),
                [1d, -2d, 3d, 0d, 5d, 4d],
                box);

            IReadOnlyList<IrValidationError> errors = IrProbe.Validate(ops);
            errors.ShouldBeEmpty($"{type} in {width}x{height}: {string.Join("; ", errors)}");
        }
    }

    [Fact]
    public void A_line_weight_the_ir_refuses_falls_back_rather_than_reaching_the_validator()
    {
        // §9.5's guard, read through the gate it names. `@lineWeight` is a plain double in the part,
        // so a file can state 0, a negative or a NaN; IrValidator refuses all three as a stroke
        // width, and Excel refuses a workbook whose lines are heavier than 1584 pt. Asserted as "no finding" AND as the fallback value, because a Build that returned
        // no ops at all would also raise no finding.
        foreach (double weight in new[] { 0d, -3d, double.NaN, double.PositiveInfinity, 1584.1, 1e39, 1e300 })
        {
            SparklineGroup group = SparklineProbe.Group(SparklineType.Line) with { LineWeightPt = weight };
            IReadOnlyList<IrOp> ops = SparklineProbe.Build(group, [1d, 2d, 3d], SparklineProbe.Box);

            IrProbe.Validate(ops).ShouldBeEmpty($"lineWeight={weight}");
            ops.OfType<IrStrokePathOp>().Single().WidthPt
                .ShouldBe(SparklineGroup.DefaultLineWeightPt, $"lineWeight={weight}");
        }
    }

    [Fact]
    public void The_same_input_draws_the_same_ops_twice()
    {
        // FS-00 §3 R4. SparklinePlot reads a group, a list and a rectangle and nothing else, so the
        // claim is cheap to hold and worth pinning: a dictionary iteration, a hash-ordered set or a
        // cached static anywhere on this path would show up as two different canonical renderings.
        foreach (string fixture in SparklineProbe.Fixtures)
        {
            IReadOnlyList<(string Host, IReadOnlyList<IrOp> Ops)> first = SparklineProbe.Drawn(fixture);
            IReadOnlyList<(string Host, IReadOnlyList<IrOp> Ops)> second = SparklineProbe.Drawn(fixture);

            second.Select(static entry => entry.Host).ShouldBe(first.Select(static entry => entry.Host));
            for (int at = 0; at < first.Count; at++)
            {
                SparklineProbe.Canonical(second[at].Ops)
                    .ShouldBe(SparklineProbe.Canonical(first[at].Ops), $"{fixture} {first[at].Host}");
            }
        }
    }

    [Fact]
    public void The_plot_area_refuses_a_rectangle_the_ir_could_not_carry()
    {
        // The contract `SparklineBox.PlotArea` states in its own `<exception>` tag. Layer 4 will be
        // the caller, and a cell rectangle is the one input it does not compute itself.
        foreach (IrRect bad in new[]
        {
            new IrRect(double.NaN, 0d, 10d, 10d),
            new IrRect(0d, double.PositiveInfinity, 10d, 10d),
            new IrRect(0d, 0d, double.NaN, 10d),
            new IrRect(0d, 0d, 10d, double.NegativeInfinity),
            new IrRect(0d, 0d, -1d, 10d),
            new IrRect(0d, 0d, 10d, -0.5d),
        })
        {
            Should.Throw<ArgumentOutOfRangeException>(() => SparklineBox.PlotArea(bad));
            Should.Throw<ArgumentOutOfRangeException>(
                () => SparklineProbe.Build(SparklineProbe.Group(SparklineType.Line), [1d, 2d], bad));
        }
    }

    [Fact]
    public void A_slot_is_refused_for_a_point_count_that_is_not_positive()
    {
        Should.Throw<ArgumentOutOfRangeException>(static () => SparklineBox.Slot(100d, 0));
        Should.Throw<ArgumentOutOfRangeException>(static () => SparklineBox.Slot(100d, -1));
    }

    [Fact]
    public void A_sparkline_with_no_points_at_all_draws_nothing_rather_than_dividing_by_its_count()
    {
        // The one input `SparklineBox.Slot` refuses, reached the way a caller would reach it: an
        // empty range. §9.3's "draws nothing and is still reported" has to hold BEFORE the slot is
        // computed, or the guard above becomes an exception on an ordinary workbook.
        foreach (SparklineType type in Enum.GetValues<SparklineType>())
        {
            SparklineProbe.Build(SparklineProbe.Group(type), [], SparklineProbe.Box).ShouldBeEmpty();
        }
    }

    [Fact]
    public void The_null_arguments_the_section_9_types_declare_are_argument_errors()
    {
        SparklineGroup group = SparklineProbe.Group(SparklineType.Line);
        Sheet sheet = CfRun.Of(CfFixtureNames.SparklineLine).Sheet;
        Sparkline sparkline = sheet.SparklineGroups[0].Sparklines[0];

        var series = SparklineSeries.InOrder(group, [new SparklineValue(1d)]);
        var values = new SparklineValues(sheet, [sheet]);

        Should.Throw<ArgumentNullException>(() => SparklinePlot.Build(null!, series, null, SparklineProbe.Box));
        Should.Throw<ArgumentNullException>(() => SparklinePlot.Build(group, null!, null, SparklineProbe.Box));
        Should.Throw<ArgumentNullException>(() => new SparklineValues(null!, [sheet]));
        Should.Throw<ArgumentNullException>(() => new SparklineValues(sheet, null!));
        Should.Throw<ArgumentNullException>(() => values.Of(null!, sparkline, out _));
        Should.Throw<ArgumentNullException>(() => values.Of(group, null!, out _));
    }

    /// <summary>Asserts a coordinate is within <paramref name="slack"/> of a closed interval.</summary>
    private static void Inside(double value, double low, double high, double slack, string host)
    {
        double.IsFinite(value).ShouldBeTrue($"{host}: {value} is not finite");
        value.ShouldBeGreaterThanOrEqualTo(low - slack - 0.005, host);
        value.ShouldBeLessThanOrEqualTo(high + slack + 0.005, host);
    }
}
