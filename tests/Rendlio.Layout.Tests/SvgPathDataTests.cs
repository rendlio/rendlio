using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-01 §2.1.1's <c>path/@d</c> row: "<b>every</b> command, absolute and relative … Implicit
/// repeated coordinate sets after a command, and commands with no separator before them, are the
/// grammar Office writes and are read."
/// </summary>
public sealed class SvgPathDataTests
{
    /// <summary>
    /// The three spellings a minifier writes that a naive scanner reads wrongly, and the reason
    /// <c>CfIconPathParser</c>'s grammar could not simply be widened to serve both callers.
    /// </summary>
    [Theory]
    [InlineData("M0 0L10 0L10 10Z", "the separator-free form")]
    [InlineData("M 0 0 L 10 0 L 10 10 Z", "the spaced form")]
    [InlineData("M0,0L10,0L10,10Z", "commas")]
    [InlineData("M 0 0 10 0 10 10 Z", "implicit repetition of M, which continues as L")]
    [InlineData("M0 0H10V10Z", "H and V, which become L")]
    [InlineData("m0 0l10 0l0 10z", "relative commands")]
    public void One_triangle_has_many_spellings_and_they_all_read_the_same(string d, string why)
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(SvgHarness.Body($"""<path d="{d}"/>"""));

        path.Select(segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'Z'], why);
        SvgGeometry.Endpoints(path).ShouldBe([(0.0, 0.0), (10.0, 0.0), (10.0, 10.0)], why);
    }

    /// <summary>
    /// Number juxtaposition: a second <c>.</c> and a sign both start a new number, because neither
    /// can continue the one before it.
    /// </summary>
    [Theory]
    [InlineData("M.5.5L1-2Z", 0.5, 0.5, 1.0, -2.0)]
    [InlineData("M0.5 0.5L1 -2Z", 0.5, 0.5, 1.0, -2.0)]
    [InlineData("M+1+2L1e1 2e-1Z", 1.0, 2.0, 10.0, 0.2)]
    public void Numbers_that_run_together_are_still_two_numbers(
        string d,
        double x0,
        double y0,
        double x1,
        double y1)
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(SvgHarness.Body($"""<path d="{d}"/>"""));

        SvgGeometry.Endpoints(path).ShouldBe([(x0, y0), (x1, y1)]);
    }

    /// <summary>
    /// Arc flags are single characters, which is what makes <c>a5 5 0 011 5</c> unambiguous: the
    /// run <c>011</c> is the large-arc flag, the sweep flag and the x coordinate. A number reader
    /// would take all three digits as eleven and then run out of arguments.
    /// </summary>
    [Fact]
    public void Arc_flags_need_no_separator_before_the_coordinate_after_them()
    {
        SvgTranslation packed = SvgHarness.Body("""<path d="M10 10a5 5 0 011 5"/>""");
        SvgTranslation spaced = SvgHarness.Body("""<path d="M10 10a5 5 0 0 1 1 5"/>""");

        packed.Outcome.ShouldBe(SvgOutcome.Rendered);
        SvgGeometry.Describe(SvgHarness.OneFill(packed))
            .ShouldBe(SvgGeometry.Describe(SvgHarness.OneFill(spaced)));

        // Relative: the arc ends at (10,10) + (1,5).
        SvgGeometry.Endpoints(SvgHarness.OneFill(packed))[^1].ShouldBe((11.0, 15.0));
    }

    /// <summary>
    /// A quadratic becomes a cubic by exact degree elevation — the same point set, which is why
    /// §2.1.1 grades <c>Q</c> and <c>T</c> <c>rendered</c> beside <c>C</c>.
    /// </summary>
    [Fact]
    public void A_quadratic_becomes_the_cubic_with_the_same_point_set()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(
            SvgHarness.Body("""<path d="M0 0Q30 60 60 0"/>"""));

        IrPathSeg curve = path.Single(segment => segment.Cmd == 'C');

        // C1 = P0 + 2/3(Q - P0), C2 = P2 + 2/3(Q - P2).
        curve.Args.ShouldBe([20.0, 40.0, 40.0, 40.0, 60.0, 0.0]);

        // And the curve really is the quadratic: sampled against B(t) = (1-t)^2 P0 + 2(1-t)t Q + t^2 P2.
        foreach ((double x, double y) in SvgGeometry.Sample(path))
        {
            double t = x / 60.0;
            double expected = 2 * (1 - t) * t * 60.0;
            y.ShouldBe(expected, tolerance: 1e-9);
        }
    }

    /// <summary>
    /// <c>S</c> and <c>T</c> reflect the previous control point about the current point — and take
    /// the current point itself when the previous command was not a curve of the same degree
    /// (SVG 1.1 §8.3.6).
    /// </summary>
    [Fact]
    public void Smooth_commands_reflect_the_previous_control_point()
    {
        IReadOnlyList<IrPathSeg> reflected = SvgHarness.OneFill(
            SvgHarness.Body("""<path d="M0 0C10 20 20 20 30 0S50 -20 60 0"/>"""));

        IrPathSeg second = reflected.Where(segment => segment.Cmd == 'C').ElementAt(1);

        // The first curve's second control point was (20,20); reflected about (30,0) that is (40,-20).
        second.Args[0].ShouldBe(40.0);
        second.Args[1].ShouldBe(-20.0);

        IReadOnlyList<IrPathSeg> unreflected = SvgHarness.OneFill(
            SvgHarness.Body("""<path d="M0 0L30 0S50 -20 60 0"/>"""));

        IrPathSeg alone = unreflected.Single(segment => segment.Cmd == 'C');

        // No cubic before it, so the first control point is the current point.
        alone.Args[0].ShouldBe(30.0);
        alone.Args[1].ShouldBe(0.0);
    }

    /// <summary>
    /// After <c>Z</c> the current point is the subpath's start, so a following relative command is
    /// relative to <em>that</em> and not to where the pen last drew (SVG 1.1 §8.3.4).
    /// </summary>
    [Fact]
    public void Close_returns_the_current_point_to_the_subpath_start()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(
            SvgHarness.Body("""<path d="M10 10L40 10L40 40Zm5 5l10 0"/>"""));

        // The second subpath starts at (10,10) + (5,5), not at (40,40) + (5,5).
        SvgGeometry.Endpoints(path).ShouldContain((15.0, 15.0));
        SvgGeometry.Endpoints(path).ShouldContain((25.0, 15.0));
    }

    /// <summary>
    /// A malformed <c>d</c> is not half-drawn. SVG's own error handling renders the prefix, which
    /// would leave a hole with nothing in the report to say so; §2.1.1's closing rule refuses the
    /// picture instead.
    /// </summary>
    [Theory]
    [InlineData("M0 0L10", "a command missing an argument")]
    [InlineData("L10 10", "a path that does not start with a moveto")]
    [InlineData("M0 0X10 10", "a letter that is not a command")]
    [InlineData("M0 0A5 5 0 2 1 10 10", "an arc flag outside {0,1}")]
    [InlineData("M0 0Z 5 5", "arguments after a close")]
    public void A_malformed_path_refuses_the_whole_picture_rather_than_drawing_a_prefix(string d, string why)
    {
        SvgTranslation translation = SvgHarness.Body($"""<path d="{d}"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Unsupported, why);
        translation.Ops.ShouldBeEmpty(why);
        SvgHarness.OnlyFinding(translation).Construct.ShouldBe(SvgConstructs.PathData, why);
    }

    /// <summary>A <c>path</c> with no <c>d</c> draws nothing and reports nothing.</summary>
    [Fact]
    public void A_path_with_no_data_is_not_a_failure()
    {
        SvgTranslation translation = SvgHarness.Body("""<path/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);
        translation.Ops.OfType<IrFillPathOp>().ShouldBeEmpty();
    }

    /// <summary>
    /// The whole grammar, in one path: every command letter in both cases, read back as one
    /// continuous figure.
    /// </summary>
    [Fact]
    public void Every_command_letter_the_row_names_is_read()
    {
        SvgTranslation translation = SvgHarness.Body(
            """<path d="M5 5 L15 5 l5 5 H30 h5 V20 v5 C40 30 45 30 50 25 c5 -5 10 -5 15 0 S75 15 80 20 s5 5 10 0 Q95 10 90 5 q-5 -5 -10 0 T60 5 t-10 0 A5 5 0 0 1 40 5 a5 5 0 1 0 -10 0 Z"/>""");

        translation.Outcome.ShouldBe(SvgOutcome.Rendered);

        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(translation);

        // Only FS-08 §3.1's four commands may reach the IR, whatever the source spelled.
        path.Select(segment => segment.Cmd).Distinct().Order().ShouldBe(['C', 'L', 'M', 'Z']);
        path[0].Cmd.ShouldBe('M');
        path[^1].Cmd.ShouldBe('Z');
    }

    /// <summary>
    /// A newline inside a <c>d</c> is a separator here, unlike in <c>CfIconPathParser</c> — a real
    /// part wraps its path data, and the asset-authoring reason that parser refuses one does not
    /// apply to a file somebody else wrote.
    /// </summary>
    [Fact]
    public void A_wrapped_path_is_read()
    {
        IReadOnlyList<IrPathSeg> path = SvgHarness.OneFill(
            SvgHarness.Body("<path d=\"M0 0\n  L10 0\n\tL10 10\n  Z\"/>"));

        SvgGeometry.Endpoints(path).ShouldBe([(0.0, 0.0), (10.0, 0.0), (10.0, 10.0)]);
    }
}
