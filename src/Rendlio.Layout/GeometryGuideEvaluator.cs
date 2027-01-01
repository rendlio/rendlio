using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-19 §2.3's guide language: the seventeen formulas of <c>a:gd/@fmla</c> and the built-in guides
/// every formula may reference, evaluated over one shape box (ECMA-376 Part 1 §20.1.9.11).
/// </summary>
/// <remarks>
/// <para>
/// <b>The shape coordinate space is the box, in the unit the caller hands it in.</b> The standard's
/// <c>w</c> and <c>h</c>
/// are "the variable width and height of the shape ... received from the shape transform"
/// (§20.1.10.76), which in a file are EMU. For a preset they are here the frame box's width and
/// height in points (FS-00 §6): every built-in length is linear in them and every adjust value is a
/// dimensionless hundred-thousandth, so evaluating in points yields coordinates already in points and
/// removes a
/// second scale — and a second scale is a second place for a rounding to differ (FS-00 §3 R4). A
/// <c>custGeom</c> may state a length outright, <c>+- r 0 9525</c>, and is evaluated in EMU.
/// Angles are absolute and are unaffected: <c>cd4</c> is 90° whatever the box is.
/// </para>
/// <para>
/// <b>Order is the standard's.</b> §20.1.9.11's note — "the order in which guides are specified
/// determines the order in which their values are calculated. For instance it is not possible to
/// specify a guide that uses another guides result when that guide has not yet been calculated" —
/// is why this is a single left-to-right pass and not a dependency solve. A guide that references a
/// later one refuses the shape rather than being resolved by a second sweep, because resolving it
/// would draw a shape the standard says cannot be drawn.
/// </para>
/// <para>
/// <b>Adjust overrides come first.</b> FS-19 §2.3 rule 2: a shape's own <c>a:avLst</c> replaces the
/// preset's defaults by name, before <c>gdLst</c> is evaluated, and a name the preset does not
/// define is ignored. Ignored rather than added, because an adjust the preset never declared is
/// referenced by no formula in it — adding it could only shadow a built-in.
/// </para>
/// <para>
/// <b>Every angle goes through <see cref="DegreeTrig"/></b> (FS-19 §2.3 rule 8). <c>libm</c>
/// differs across platforms and a preset's outline must not, so <c>sin</c>, <c>cos</c>, <c>tan</c>,
/// <c>at2</c>, <c>cat2</c> and <c>sat2</c> all route there and this file names no
/// <c>System.Math</c> trigonometric function at all. <c>ShapeGeometryCensusTests</c> holds
/// that by reading these sources.
/// </para>
/// <para>
/// <b>Refusal, never invention</b> (FS-19 §2.3 rule 7). An undefined name, a division by zero, a
/// square root of a negative and a non-finite result each yield a
/// <see cref="GeometryRefusal"/> and no value. There is no clamp and no substitute: FS-19's arm for
/// an unevaluable guide is that nothing is drawn in the outline and W4210 says so.
/// </para>
/// </remarks>
internal sealed class GeometryGuideEvaluator
{
    /// <summary>
    /// The built-in guides that do not depend on the box: the eight circle fractions, plus the two
    /// edges the standard fixes at zero. Angles are in 60000ths of a degree (§20.1.10.3).
    /// </summary>
    /// <remarks>
    /// Transcribed from §20.1.10.76's own table, which states each as a constant: <c>cd2</c>
    /// "16200000.0"-style values for the quarters and eighths, and <c>l</c>/<c>t</c> as "0" because
    /// "the left edge of the shape is considered the horizontal 0 point".
    /// </remarks>
    private static readonly ImmutableDictionary<string, double> FixedBuiltins =
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["l"] = 0.0,
            ["t"] = 0.0,
            ["cd2"] = 10_800_000.0,
            ["cd4"] = 5_400_000.0,
            ["cd8"] = 2_700_000.0,
            ["3cd4"] = 16_200_000.0,
            ["3cd8"] = 8_100_000.0,
            ["5cd8"] = 13_500_000.0,
            ["7cd8"] = 18_900_000.0,
        }.ToImmutableDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The divisors of the <c>wdN</c> family — <c>wdN = w / N</c> (§20.1.10.76).
    /// </summary>
    /// <remarks>
    /// <b>Four of these are FS-19's and not the standard's table's.</b> §20.1.10.76 states
    /// <c>wd2 wd3 wd4 wd5 wd6 wd8 wd10</c> and <c>hd2 hd3 hd4 hd5 hd6 hd8</c>, and stops there —
    /// yet the attachment's own definitions reference <c>wd32</c> 51 times, <c>hd10</c> twice and
    /// <c>wd12</c> once. FS-19 §2.3's built-in list carries all four, so they are implemented, and
    /// the value each takes extends the naming scheme the table states for its own members rather
    /// than being read off a sentence. <b>FS-19 OPEN-28</b> is that row.
    /// </remarks>
    private static readonly (string Name, double Divisor)[] WidthFractions =
    [
        ("wd2", 2.0), ("wd3", 3.0), ("wd4", 4.0), ("wd5", 5.0), ("wd6", 6.0),
        ("wd8", 8.0), ("wd10", 10.0), ("wd12", 12.0), ("wd32", 32.0),
    ];

    /// <summary>The divisors of the <c>hdN</c> family — <c>hdN = h / N</c> (§20.1.10.76).</summary>
    private static readonly (string Name, double Divisor)[] HeightFractions =
    [
        ("hd2", 2.0), ("hd3", 3.0), ("hd4", 4.0), ("hd5", 5.0), ("hd6", 6.0),
        ("hd8", 8.0), ("hd10", 10.0), ("hd12", 12.0),
    ];

    /// <summary>The divisors of the <c>ssdN</c> family — <c>ssdN = ss / N</c> (§20.1.10.76).</summary>
    private static readonly (string Name, double Divisor)[] ShortestSideFractions =
    [
        ("ssd2", 2.0), ("ssd4", 4.0), ("ssd6", 6.0), ("ssd8", 8.0),
        ("ssd16", 16.0), ("ssd32", 32.0),
    ];

    private readonly Dictionary<string, double> _values;

    private GeometryGuideEvaluator(Dictionary<string, double> values)
    {
        _values = values;
    }

    /// <summary>
    /// Every name this evaluator can resolve without a declaration — FS-19 §2.3's built-in list.
    /// </summary>
    /// <remarks>
    /// Exposed so the suite can hold the list against FS-19's own sentence rather than against a
    /// second transcription of it.
    /// </remarks>
    internal static ImmutableArray<string> BuiltinNames { get; } = BuildBuiltinNames();

    /// <summary>
    /// Evaluates a definition's guides over a box, applying FS-19 §2.3 rule 2's adjust overrides
    /// first.
    /// </summary>
    /// <param name="definition">The preset or custom geometry whose guides are to be evaluated.</param>
    /// <param name="width">
    /// The shape box's width: in points for a preset, and in EMU for a geometry of the file's own, whose
    /// literals are EMU (<see cref="PresetGeometryDefinition.UnitsPerPoint"/>).
    /// </param>
    /// <param name="height">The shape box's height, in the same unit.</param>
    /// <param name="adjustOverrides">
    /// The shape's own <c>a:avLst</c>, by guide name: the raw <c>val</c> numbers, already parsed. A
    /// name the definition does not declare is ignored (rule 2). <see langword="null"/> for none.
    /// </param>
    /// <param name="evaluator">The populated evaluator, or <see langword="null"/> on a refusal.</param>
    /// <param name="refusal">The refusal, or <see langword="null"/> on success.</param>
    /// <param name="flat">
    /// Whether the frame has no height or no width (FS-19 §10.1). A quotient over nought is nought there: a freeform
    /// that Office drew level states <c>*/ 0 h 0</c> for each of its connection sites, and Excel draws the line.
    /// </param>
    /// <returns><see langword="true"/> when every guide evaluated to a finite number.</returns>
    internal static bool TryEvaluate(
        PresetGeometryDefinition definition,
        double width,
        double height,
        IReadOnlyDictionary<string, double>? adjustOverrides,
        [NotNullWhen(true)] out GeometryGuideEvaluator? evaluator,
        [NotNullWhen(false)] out GeometryRefusal? refusal,
        bool flat = false)
    {
        ArgumentNullException.ThrowIfNull(definition);

        evaluator = null;
        refusal = null;

        if (!double.IsFinite(width) || !double.IsFinite(height))
        {
            refusal = GeometryRefusal.BadBox("a side is not a finite number");
            return false;
        }

        if (width < 0.0 || height < 0.0)
        {
            refusal = GeometryRefusal.BadBox("a side is negative");
            return false;
        }

        Dictionary<string, double> values = Builtins(width, height);

        // Rule 2, first half: the preset's own avLst defaults.
        foreach (GeometryGuide adjust in definition.AdjustValues)
        {
            if (!TryFormula(adjust, values, flat, out double value, out refusal))
            {
                return false;
            }

            values[adjust.Name] = value;
        }

        // Rule 2, second half: the shape's avLst replaces a default BY NAME, and a name the preset
        // does not define is ignored. Read off the preset's own declaration list rather than off
        // the override dictionary, so the "ignored" half needs no separate check.
        if (adjustOverrides is not null)
        {
            foreach (GeometryGuide adjust in definition.AdjustValues)
            {
                if (adjustOverrides.TryGetValue(adjust.Name, out double stated))
                {
                    if (!double.IsFinite(stated))
                    {
                        refusal = GeometryRefusal.NotFinite(
                            $"the shape's adjust value for '{adjust.Name}'");
                        return false;
                    }

                    values[adjust.Name] = stated;
                }
            }
        }

        // Then gdLst, left to right, each formula seeing only what came before it.
        foreach (GeometryGuide guide in definition.Guides)
        {
            if (!TryFormula(guide, values, flat, out double value, out refusal))
            {
                return false;
            }

            values[guide.Name] = value;
        }

        evaluator = new GeometryGuideEvaluator(values);
        return true;
    }

    /// <summary>
    /// Resolves one path argument — a guide name or a literal — to a number.
    /// </summary>
    /// <param name="token">The <c>@x</c>, <c>@y</c>, <c>@wR</c>, <c>@stAng</c>… text.</param>
    /// <param name="where">What referenced it, for the refusal's detail.</param>
    /// <param name="value">The value, or <c>0</c> on a refusal.</param>
    /// <param name="refusal">The refusal, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the token resolved to a finite number.</returns>
    /// <remarks>
    /// <c>ST_AdjCoordinate</c> and <c>ST_AdjAngle</c> are each a union of a number and a guide name
    /// (§20.1.10.2, §20.1.10.1), so a path argument is one or the other and this is where the
    /// choice is made.
    /// </remarks>
    internal bool TryResolve(
        string token,
        string where,
        out double value,
        [NotNullWhen(false)] out GeometryRefusal? refusal)
    {
        ArgumentNullException.ThrowIfNull(token);
        return TryResolve(token, where, _values, out value, out refusal);
    }

    /// <summary>The value of one already-evaluated guide, for the suite and for §7.1's text rect.</summary>
    /// <param name="name">The guide or built-in name.</param>
    /// <param name="value">The value, or <c>0</c> when the name is not defined.</param>
    /// <returns><see langword="true"/> when the name is defined.</returns>
    internal bool TryGetValue(string name, out double value)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _values.TryGetValue(name, out value);
    }

    /// <summary>Builds the built-in guide table for one box (§20.1.10.76).</summary>
    private static Dictionary<string, double> Builtins(double width, double height)
    {
        Dictionary<string, double> values = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, double> fixedValue in FixedBuiltins)
        {
            values[fixedValue.Key] = fixedValue.Value;
        }

        // "Shape Width ('w') ... received from the shape transform"; "Shape Right Edge ('r') -
        // Constant value of 'w'"; "Shape Bottom Edge ('b') - Constant value of 'h'".
        values["w"] = width;
        values["h"] = height;
        values["r"] = width;
        values["b"] = height;

        // "Horizontal Center ('hc') - Calculated value of '*/ w 1.0 2.0'", and vc from h.
        values["hc"] = width / 2.0;
        values["vc"] = height / 2.0;

        // "Shortest Side of Shape ('ss') - Calculated value of 'min w h'"; ls is 'max w h'.
        double shortest = Math.Min(width, height);
        values["ss"] = shortest;
        values["ls"] = Math.Max(width, height);

        foreach ((string name, double divisor) in WidthFractions)
        {
            values[name] = width / divisor;
        }

        foreach ((string name, double divisor) in HeightFractions)
        {
            values[name] = height / divisor;
        }

        foreach ((string name, double divisor) in ShortestSideFractions)
        {
            values[name] = shortest / divisor;
        }

        return values;
    }

    private static ImmutableArray<string> BuildBuiltinNames()
    {
        ImmutableArray<string>.Builder built = ImmutableArray.CreateBuilder<string>();
        built.AddRange("l", "t", "r", "b", "w", "h", "hc", "vc", "ss", "ls");
        foreach ((string name, double _) in WidthFractions)
        {
            built.Add(name);
        }

        foreach ((string name, double _) in HeightFractions)
        {
            built.Add(name);
        }

        foreach ((string name, double _) in ShortestSideFractions)
        {
            built.Add(name);
        }

        built.AddRange("cd2", "cd4", "cd8", "3cd4", "3cd8", "5cd8", "7cd8");
        return built.ToImmutable();
    }

    /// <summary>The angle of a point; in a flat frame the point at the origin has the angle nought.</summary>
    private static double Angle(double y, double x, bool flat) =>
        flat && x == 0.0 && y == 0.0 ? 0.0 : DegreeTrig.Atan2(y, x);

    /// <summary>Evaluates one <c>@fmla</c> against the values already in hand.</summary>
    private static bool TryFormula(
        GeometryGuide guide,
        Dictionary<string, double> values,
        bool flat,
        out double result,
        [NotNullWhen(false)] out GeometryRefusal? refusal)
    {
        result = 0.0;
        refusal = null;

        string formula = guide.Formula;

        // Space separated, left to right (§20.1.9.11). Split on any run of whitespace so a
        // transcription that carried a tab or a double space reads the same as one that did not.
        string[] parts = formula.Split(
            (char[])[' ', '\t', '\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0)
        {
            refusal = GeometryRefusal.Malformed(formula, "it is empty");
            return false;
        }

        string op = parts[0];
        int arity = parts.Length - 1;

        int expected = Arity(op);
        if (expected < 0)
        {
            refusal = GeometryRefusal.Malformed(
                formula,
                $"'{op}' is not one of the seventeen operators §20.1.9.11 defines");
            return false;
        }

        // "+- x y z" may be followed by one value more, which counts for nothing: the standard's own circularArrow,
        // leftCircularArrow and leftRightCircularArrow are written so, and Excel takes it in a file's geometry too. It
        // opens no file that states a value too many for another operator (FS-19 §2.3, measured).
        if (arity != expected && !(arity == 4 && op == "+-"))
        {
            refusal = GeometryRefusal.Malformed(
                formula,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"'{op}' takes {expected} argument(s) and has {arity}"));
            return false;
        }

        // Three locals rather than a buffer: the arity is at most three and every operator below
        // names its arguments positionally, so a loop over an array would add an allocation per
        // formula to a pass that runs once per guide of every shape on the page.
        double a0 = 0.0;
        double a1 = 0.0;
        double a2 = 0.0;
        if (arity >= 1 && !TryArgument(parts[1], guide, values, out a0, out refusal))
        {
            return false;
        }

        if (arity >= 2 && !TryArgument(parts[2], guide, values, out a1, out refusal))
        {
            return false;
        }

        if (arity >= 3 && !TryArgument(parts[3], guide, values, out a2, out refusal))
        {
            return false;
        }

        // Each case is §20.1.9.11's own "Usage" line, in its own spelling.
        switch (op)
        {
            case "*/":                                  // "*/ x y z" = ((x * y) / z)
                if (a2 == 0.0 && !flat)
                {
                    refusal = GeometryRefusal.DividedByZero(formula);
                    return false;
                }

                result = a2 == 0.0 ? 0.0 : a0 * a1 / a2;
                break;

            case "+-":                                  // "+- x y z" = ((x + y) - z)
                result = a0 + a1 - a2;
                break;

            case "+/":                                  // "+/ x y z" = ((x + y) / z)
                if (a2 == 0.0 && !flat)
                {
                    refusal = GeometryRefusal.DividedByZero(formula);
                    return false;
                }

                result = a2 == 0.0 ? 0.0 : (a0 + a1) / a2;
                break;

            case "?:":                                  // if (x > 0) then y else z
                result = a0 > 0.0 ? a1 : a2;
                break;

            case "abs":                                 // if (x < 0) then -x else x
                result = Math.Abs(a0);
                break;

            case "at2":                                 // "at2 x y" = arctan(y / x)
                result = Angle(a1, a0, flat);
                break;

            case "cat2":                                // "cat2 x y z" = x * cos(arctan(z / y))
                result = a0 * DegreeTrig.Cos(Angle(a2, a1, flat));
                break;

            case "cos":                                 // "cos x y" = x * cos(y)
                result = a0 * DegreeTrig.Cos(a1);
                break;

            case "max":                                 // if (x > y) then x else y
                result = Math.Max(a0, a1);
                break;

            case "min":                                 // if (x < y) then x else y
                result = Math.Min(a0, a1);
                break;

            case "mod":                                 // "mod x y z" = sqrt(x^2 + y^2 + z^2)
                result = Math.Sqrt((a0 * a0) + (a1 * a1) + (a2 * a2));
                break;

            case "pin":                                 // clamp y into [x, z]
                if (a1 < a0)
                {
                    result = a0;
                }
                else if (a1 > a2)
                {
                    result = a2;
                }
                else
                {
                    result = a1;
                }

                break;

            case "sat2":                                // "sat2 x y z" = x * sin(arctan(z / y))
                result = a0 * DegreeTrig.Sin(Angle(a2, a1, flat));
                break;

            case "sin":                                 // "sin x y" = x * sin(y)
                result = a0 * DegreeTrig.Sin(a1);
                break;

            case "sqrt":                                // "sqrt x" = sqrt(x)
                if (a0 < 0.0)
                {
                    refusal = GeometryRefusal.NegativeRoot(formula);
                    return false;
                }

                result = Math.Sqrt(a0);
                break;

            case "tan":                                 // "tan x y" = x * tan(y)
                result = a0 * DegreeTrig.Tan(a1);
                break;

            case "val":                                 // "val x" = x
                result = a0;
                break;

            default:
                // Unreachable: Arity above accepts exactly the cases enumerated here, and
                // GeometryGuideEvaluatorTests holds the two lists against each other.
                refusal = GeometryRefusal.Malformed(formula, $"'{op}' has an arity but no evaluation");
                return false;
        }

        if (!double.IsFinite(result))
        {
            refusal = GeometryRefusal.NotFinite(formula);
            return false;
        }

        return true;
    }

    /// <summary>
    /// How many arguments each operator takes (§20.1.9.11), or <c>-1</c> for a name that is not one
    /// of the seventeen.
    /// </summary>
    internal static int Arity(string op)
    {
        ArgumentNullException.ThrowIfNull(op);
        return op switch
        {
            "abs" or "sqrt" or "val" => 1,
            "at2" or "cos" or "max" or "min" or "sin" or "tan" => 2,
            "*/" or "+-" or "+/" or "?:" or "cat2" or "mod" or "pin" or "sat2" => 3,
            _ => -1,
        };
    }

    private static bool TryResolve(
        string token,
        string where,
        Dictionary<string, double> values,
        out double value,
        [NotNullWhen(false)] out GeometryRefusal? refusal)
    {
        TokenFailure failure = ResolveToken(token, values, out value);
        if (failure == TokenFailure.None)
        {
            refusal = null;
            return true;
        }

        refusal = Refusal(failure, token, where);
        return false;
    }

    /// <summary>
    /// Resolves one operand of a guide formula, composing the refusal's <c>where</c> text only if it
    /// refuses.
    /// </summary>
    /// <remarks>
    /// The text names the guide and its formula, and nothing but a refusal reads it — so it is built
    /// in the failure arm rather than once per operand, for the reason the three locals above are
    /// locals: this pass runs once per guide of every shape on the page.
    /// </remarks>
    private static bool TryArgument(
        string token,
        GeometryGuide guide,
        Dictionary<string, double> values,
        out double value,
        [NotNullWhen(false)] out GeometryRefusal? refusal)
    {
        TokenFailure failure = ResolveToken(token, values, out value);
        if (failure == TokenFailure.None)
        {
            refusal = null;
            return true;
        }

        refusal = Refusal(failure, token, $"{guide.Name}=\"{guide.Formula}\"");
        return false;
    }

    /// <summary>Turns a resolution failure into rule 7's refusal.</summary>
    private static GeometryRefusal Refusal(TokenFailure failure, string token, string where) =>
        failure == TokenFailure.NotFinite
            ? GeometryRefusal.NotFinite($"the literal '{token}' in {where}")
            : GeometryRefusal.Undefined(token, where);

    /// <summary>
    /// Resolves a token to a number, reporting how it failed rather than why — the refusal's text is
    /// the caller's, and only the caller knows what referenced the token.
    /// </summary>
    private static TokenFailure ResolveToken(string token, Dictionary<string, double> values, out double value)
    {
        if (values.TryGetValue(token, out value))
        {
            return TokenFailure.None;
        }

        // A literal. Invariant culture and a fixed style set: the same text must parse to the same
        // number under every thread culture (FS-00 §3 R4), and nothing in DrawingML writes a
        // thousands separator, an exponent or a currency symbol. AllowDecimalPoint because
        // §20.1.10.76's own formulas are written "*/ w 1.0 2.0" — the union that admits a literal
        // does not restrict it to an integer.
        if (double.TryParse(
            token,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out value))
        {
            if (double.IsFinite(value))
            {
                return TokenFailure.None;
            }

            value = 0.0;
            return TokenFailure.NotFinite;
        }

        value = 0.0;
        return TokenFailure.Undefined;
    }

    /// <summary>How a token failed to resolve, before a refusal has been worded for it.</summary>
    private enum TokenFailure
    {
        /// <summary>It resolved.</summary>
        None,

        /// <summary>It is neither a defined name nor a number.</summary>
        Undefined,

        /// <summary>It parsed as a number that is not finite.</summary>
        NotFinite,
    }
}
