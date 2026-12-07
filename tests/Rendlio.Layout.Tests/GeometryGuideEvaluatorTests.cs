using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §2.3's guide language, operator by operator, against ECMA-376 Part 1 §20.1.9.11's own
/// "Usage" lines — and the built-in table against §20.1.10.76's.
/// </summary>
public sealed class GeometryGuideEvaluatorTests
{
    /// <summary>
    /// §20.1.9.11's seventeen formulas, each with its arity and a case whose expected value the
    /// standard's own usage line determines.
    /// </summary>
    /// <remarks>
    /// The arguments are literals rather than guides, so every row is checkable against the quoted
    /// usage line without a box in the way. The sign cases are chosen where the standard's wording
    /// is a decision rather than arithmetic: <c>?:</c> tests <c>x &gt; 0</c> strictly at zero,
    /// <c>pin</c> tests both bounds and the pass-through, <c>+/</c> tests that the division is of
    /// the sum, and <c>abs</c> tests a negative.
    /// </remarks>
    public static TheoryData<string, double> Operators
    {
        get
        {
            TheoryData<string, double> data = [];

            // "*/ x y z" = ((x * y) / z)
            data.Add("*/ 7 6 4", 10.5);

            // "+- x y z" = ((x + y) - z)
            data.Add("+- 7 6 4", 9.0);

            // "+/ x y z" = ((x + y) / z) — not x + (y/z), which is what the other reading gives.
            data.Add("+/ 7 6 4", 3.25);

            // "?: x y z" = if (x > 0), then y, else z. Strictly greater, so zero takes z.
            data.Add("?: 1 20 30", 20.0);
            data.Add("?: 0 20 30", 30.0);
            data.Add("?: -1 20 30", 30.0);

            // "abs x" = if (x < 0), then (-1) * x, else x
            data.Add("abs -7", 7.0);
            data.Add("abs 7", 7.0);

            // "at2 x y" = arctan(y / x), in 60000ths of a degree
            data.Add("at2 1 1", 2_700_000.0);
            data.Add("at2 -1 0", 10_800_000.0);

            // "cat2 x y z" = x * cos(arctan(z / y))
            data.Add("cat2 10 1 1", 10.0 * 0.70710678118654752);

            // "cos x y" = x * cos(y)
            data.Add("cos 10 0", 10.0);
            data.Add("cos 10 10800000", -10.0);

            // "max x y" / "min x y"
            data.Add("max 7 6", 7.0);
            data.Add("max -7 -6", -6.0);
            data.Add("min 7 6", 6.0);
            data.Add("min -7 -6", -7.0);

            // "mod x y z" = sqrt(x^2 + y^2 + z^2). The standard's own text writes the second and
            // third terms as `b` and `c` — a typo for `y` and `z`; the arity is 3 and the figure is
            // the Euclidean norm, which 3-4-12 makes checkable: sqrt(9 + 16 + 144) = 13.
            data.Add("mod 3 4 12", 13.0);
            data.Add("mod -3 -4 -12", 13.0);

            // "pin x y z" = if (y < x) then x, else if (y > z) then z, else y
            data.Add("pin 10 5 20", 10.0);
            data.Add("pin 10 15 20", 15.0);
            data.Add("pin 10 25 20", 20.0);

            // "sat2 x y z" = x * sin(arctan(z / y))
            data.Add("sat2 10 1 1", 10.0 * 0.70710678118654752);

            // "sin x y" = x * sin(y)
            data.Add("sin 10 5400000", 10.0);
            data.Add("sin 10 0", 0.0);

            // "sqrt x"
            data.Add("sqrt 16", 4.0);
            data.Add("sqrt 0", 0.0);

            // "tan x y" = x * tan(y)
            data.Add("tan 10 2700000", 10.0);
            data.Add("tan 10 0", 0.0);

            // "val x"
            data.Add("val -12345", -12345.0);

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Operators))]
    public void Each_operator_evaluates_as_its_own_usage_line_states(string formula, double expected)
    {
        Evaluate(formula).ShouldBe(expected, 1e-9, formula);
    }

    [Fact]
    public void The_seventeen_operators_the_standard_defines_are_exactly_the_ones_with_an_arity()
    {
        // §20.1.9.11: "There are a total of 17 different formulas available." Both directions —
        // an operator with an arity and no evaluation would fall through the switch's default, and
        // one with an evaluation and no arity is unreachable.
        string[] seventeen =
        [
            "*/", "+-", "+/", "?:", "abs", "at2", "cat2", "cos", "max", "min", "mod", "pin",
            "sat2", "sin", "sqrt", "tan", "val",
        ];

        seventeen.Length.ShouldBe(17);

        foreach (string op in seventeen)
        {
            GeometryGuideEvaluator.Arity(op).ShouldBeGreaterThan(0, op);
        }

        foreach (string notAnOperator in (string[])["", "+", "**", "atan2", "Val", "VAL", "sinh"])
        {
            GeometryGuideEvaluator.Arity(notAnOperator).ShouldBe(-1, notAnOperator);
        }

        // And every one of the seventeen actually produces a value rather than falling through to
        // the "has an arity but no evaluation" refusal, which would be invisible to the arity check.
        foreach (string op in seventeen)
        {
            int arity = GeometryGuideEvaluator.Arity(op);
            string formula = op + string.Concat(Enumerable.Repeat(" 1", arity));
            Should.NotThrow(() => Evaluate(formula), formula);
        }
    }

    [Fact]
    public void The_built_in_guides_are_FS_19_2_3s_list_and_the_standards_values()
    {
        // §20.1.10.76's table, at a box where every family's arithmetic is checkable by eye.
        PresetGeometryDefinition probe = Probe([], "val 0");
        GeometryGuideEvaluator.TryEvaluate(probe, 96.0, 48.0, null, out GeometryGuideEvaluator? guides, out _)
            .ShouldBeTrue();

        (string Name, double Expected)[] expected =
        [
            // "Shape Left Edge ('l') - Constant value of '0'"; t likewise.
            ("l", 0.0), ("t", 0.0),

            // "Shape Right Edge ('r') - Constant value of 'w'"; b is 'h'.
            ("r", 96.0), ("b", 48.0), ("w", 96.0), ("h", 48.0),

            // "Horizontal Center ('hc') - Calculated value of '*/ w 1.0 2.0'"; vc from h.
            ("hc", 48.0), ("vc", 24.0),

            // "Shortest Side ('ss') - Calculated value of 'min w h'"; ls is 'max w h'.
            ("ss", 48.0), ("ls", 96.0),

            ("wd2", 48.0), ("wd3", 32.0), ("wd4", 24.0), ("wd5", 19.2), ("wd6", 16.0),
            ("wd8", 12.0), ("wd10", 9.6), ("wd12", 8.0), ("wd32", 3.0),

            ("hd2", 24.0), ("hd3", 16.0), ("hd4", 12.0), ("hd5", 9.6), ("hd6", 8.0),
            ("hd8", 6.0), ("hd10", 4.8), ("hd12", 4.0),

            ("ssd2", 24.0), ("ssd4", 12.0), ("ssd6", 8.0), ("ssd8", 6.0),
            ("ssd16", 3.0), ("ssd32", 1.5),

            // "1/2 of a Circle ('cd2') - Constant value of '10800000.0' … equivalent to 180
            // degrees", and the rest of the circle fractions verbatim.
            ("cd2", 10_800_000.0), ("cd4", 5_400_000.0), ("cd8", 2_700_000.0),
            ("3cd4", 16_200_000.0), ("3cd8", 8_100_000.0), ("5cd8", 13_500_000.0),
            ("7cd8", 18_900_000.0),
        ];

        foreach ((string name, double value) in expected)
        {
            guides!.TryGetValue(name, out double actual).ShouldBeTrue(name);
            actual.ShouldBe(value, 1e-12, name);
        }

        // The published list and the implemented table are the same set, in both directions.
        GeometryGuideEvaluator.BuiltinNames.Order(StringComparer.Ordinal).ShouldBe(
            expected.Select(static e => e.Name).Order(StringComparer.Ordinal),
            Case.Sensitive);
    }

    [Fact]
    public void FS_19_2_3_publishes_the_same_built_in_list_this_type_implements()
    {
        // The FS text is the requirement, so the implemented set has to be the document's set.
        // Read out of §2.3's own sentence, which spells the names inside one backtick run.
        string document = RepoPaths.Text("docs/FS/FS-19-drawing-shapes.md");
        int start = document.IndexOf(
            "Built-in guides, available to every formula without being declared:",
            StringComparison.Ordinal);
        start.ShouldBeGreaterThan(0);

        int open = document.IndexOf('`', start);
        int close = document.IndexOf('`', open + 1);
        open.ShouldBeGreaterThan(0);
        close.ShouldBeGreaterThan(open);

        string[] listed = document[(open + 1)..close]
            .Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        listed.Order(StringComparer.Ordinal).ShouldBe(
            GeometryGuideEvaluator.BuiltinNames.Order(StringComparer.Ordinal),
            Case.Sensitive,
            "FS-19 §2.3's built-in list and GeometryGuideEvaluator's table are two spellings of one "
            + "set; four of them (wd12, wd32, hd10, hd12) are FS-19's rather than §20.1.10.76's, "
            + "which is FS-19 OPEN-28");
    }

    [Fact]
    public void Angles_are_60000ths_of_a_degree_everywhere_in_the_language()
    {
        // FS-19 §2.3 rule 1. The falsifier is a unit confusion: if `cos x y` read y as degrees,
        // `cos 1 10800000` would be cos(10 800 000°) — some other number entirely — and if it read
        // radians it would be cos(10.8 million rad). Only the stated unit gives −1.
        Evaluate("cos 1 10800000").ShouldBe(-1.0);
        Evaluate("sin 1 5400000").ShouldBe(1.0);

        // And the circle constants are consistent with it: cd4 is a quarter turn.
        PresetGeometryDefinition probe = Probe([], "sin 1 cd4");
        GeometryGuideEvaluator.TryEvaluate(probe, 10.0, 10.0, null, out GeometryGuideEvaluator? guides, out _)
            .ShouldBeTrue();
        guides!.TryGetValue("g", out double value).ShouldBeTrue();
        value.ShouldBe(1.0);
    }

    [Fact]
    public void A_shapes_adjust_replaces_the_presets_default_before_gdLst_is_evaluated()
    {
        // FS-19 §2.3 rule 2, both halves in one definition: the guide reads the adjust, so an
        // override applied AFTER gdLst would leave the guide on the default and this assertion
        // would read 250 rather than 900.
        PresetGeometryDefinition definition = CustomGeometry.ToDefinition(
            [new GeometryGuide("adj", "val 25000")],
            [new GeometryGuide("g", "*/ 1000 adj 100000")],
            null,
            [new GeometryPath(0, 0, GeometryPathFill.Norm, true, false,
                [new GeometryPathCommand(GeometryCommand.MoveTo, ["l", "t"]),
                 new GeometryPathCommand(GeometryCommand.LnTo, ["g", "b"])])]);

        GeometryGuideEvaluator.TryEvaluate(definition, 10.0, 10.0, null, out GeometryGuideEvaluator? plain, out _)
            .ShouldBeTrue();
        plain!.TryGetValue("g", out double byDefault).ShouldBeTrue();
        byDefault.ShouldBe(250.0);

        GeometryGuideEvaluator.TryEvaluate(
            definition,
            10.0,
            10.0,
            new Dictionary<string, double> { ["adj"] = 90_000.0 },
            out GeometryGuideEvaluator? overridden,
            out _).ShouldBeTrue();
        overridden!.TryGetValue("g", out double stated).ShouldBeTrue();
        stated.ShouldBe(900.0);
    }

    [Fact]
    public void A_literal_parses_the_same_way_under_any_thread_culture()
    {
        // FS-00 §3 R4. de-DE reads "." as a thousands separator and "," as the decimal point, so a
        // culture-sensitive parse would read "1.5" as 15 — and tr-TR is the pair this project's
        // other culture suites use for the fold. The evaluator has to be blind to both.
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in (string[])["de-DE", "tr-TR", "en-US"])
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);

                // The decimal form is §20.1.10.76's own spelling — "*/ w 1.0 2.0" — so it has to
                // parse, and it has to parse as one and a half rather than as fifteen.
                Evaluate("val 1.5").ShouldBe(1.5, name);
                Evaluate("*/ 100 1.0 8.0").ShouldBe(12.5, name);
                Evaluate("val -2").ShouldBe(-2.0, name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void A_negative_or_non_finite_box_is_refused_before_any_guide_is_read()
    {
        PresetGeometryDefinition probe = Probe([], "val 1");

        GeometryGuideEvaluator.TryEvaluate(probe, -1.0, 10.0, null, out _, out GeometryRefusal? negative)
            .ShouldBeFalse();
        negative!.Kind.ShouldBe(GeometryRefusalKind.DegenerateBox);

        GeometryGuideEvaluator.TryEvaluate(probe, double.NaN, 10.0, null, out _, out GeometryRefusal? nan)
            .ShouldBeFalse();
        nan!.Kind.ShouldBe(GeometryRefusalKind.DegenerateBox);

        // A zero-sided box is NOT refused: it is a legal frame rectangle, every built-in length is
        // zero in it, and the outline it yields is degenerate rather than undefined. FS-19 states
        // no minimum, so none is invented.
        GeometryGuideEvaluator.TryEvaluate(probe, 0.0, 0.0, null, out GeometryGuideEvaluator? zero, out _)
            .ShouldBeTrue();
        zero!.TryGetValue("ss", out double ss).ShouldBeTrue();
        ss.ShouldBe(0.0);
    }

    [Fact]
    public void A_formula_split_on_any_whitespace_reads_the_same_as_one_split_on_spaces()
    {
        // §20.1.9.11's formulas are space separated, and the attachment writes them that way — but
        // a custGeom in a real file is producer output and a tab or a double space is a thing a
        // producer does. Reading them the same is cheaper than a rule about which is canonical.
        Evaluate("*/  7   6  4").ShouldBe(10.5);
        Evaluate("*/\t7\t6\t4").ShouldBe(10.5);
    }

    private static double Evaluate(string formula)
    {
        PresetGeometryDefinition probe = Probe([], formula);
        GeometryGuideEvaluator.TryEvaluate(probe, 10.0, 10.0, null, out GeometryGuideEvaluator? guides, out GeometryRefusal? refusal)
            .ShouldBeTrue($"{formula}: {refusal?.Detail}");

        guides!.TryGetValue("g", out double value).ShouldBeTrue(formula);
        return value;
    }

    private static PresetGeometryDefinition Probe(
        ImmutableArray<GeometryGuide> adjusts,
        string formula)
        => CustomGeometry.ToDefinition(
            adjusts,
            [new GeometryGuide("g", formula)],
            null,
            [
                new GeometryPath(0, 0, GeometryPathFill.Norm, true, false,
                [
                    new GeometryPathCommand(GeometryCommand.MoveTo, ["l", "t"]),
                    new GeometryPathCommand(GeometryCommand.LnTo, ["r", "b"]),
                ]),
            ]);
}
