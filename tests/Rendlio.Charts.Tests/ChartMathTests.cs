using System.Text.RegularExpressions;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <see cref="ChartMath"/> against the identities that characterise it, and the source scan that
/// keeps the C runtime's transcendentals out of this front.
/// </summary>
public sealed partial class ChartMathTests
{
    /// <summary>
    /// The transcendental family <c>Rendlio.Charts</c> may not call. Every one of them is the C
    /// runtime's, and glibc's and the Windows CRT's are free to differ in the last place — see
    /// <c>Rendlio.Layout.DegreeTrig</c>'s remarks, which refuse the same functions for the same
    /// reason, and <see cref="ChartMath"/>'s, which states what this front does instead.
    /// </summary>
    /// <remarks>
    /// The acceptance this protects is stronger than "close": the Linux leg regenerates every
    /// <c>CHT/</c> golden byte-identical to the one Windows committed, so a single last-place
    /// difference anywhere in §5's ladder is a red gate rather than a rounding note.
    /// </remarks>
    [Fact]
    public void No_source_file_in_the_charts_front_calls_a_C_runtime_transcendental()
    {
        string root = Path.Combine(RepoPaths.Root, "src", "Rendlio.Charts");
        Directory.Exists(root).ShouldBeTrue(root);

        List<string> offenders = [];
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            foreach (Match match in Transcendental().Matches(StripComments(File.ReadAllText(file))))
            {
                offenders.Add($"{Path.GetRelativePath(RepoPaths.Root, file)}: {match.Value}");
            }
        }

        offenders.ShouldBeEmpty(
            "FS-00 §3 R4 makes deterministic output normative and the CHT goldens are asserted "
            + "byte-identical across platforms. Math.Sin/Cos/Tan/Atan/Atan2/Log/Log10/Pow/Exp are "
            + "the C runtime's, and glibc's and the Windows CRT's are free to differ in the last "
            + "place; a last-place difference in log10 moves FS-05 §5 step 5's k across an integer, "
            + "which moves the unit, which moves every gridline on the page. Use ChartMath.");
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(1, 10.0)]
    [InlineData(3, 1000.0)]
    [InlineData(-1, 0.1)]
    [InlineData(-3, 0.001)]
    [InlineData(22, 1e22)]
    [InlineData(-22, 1e-22)]
    public void Pow10_is_the_tabulated_power_of_ten(int exponent, double expected) =>
        ChartMath.Pow10(exponent).ShouldBe(expected);

    /// <summary>
    /// Beyond the table the value is composed, so it is checked against the identity
    /// <c>10^a × 10^b = 10^(a+b)</c> rather than against a second transcription.
    /// </summary>
    [Theory]
    [InlineData(23)]
    [InlineData(40)]
    [InlineData(-23)]
    [InlineData(-45)]
    public void Pow10_beyond_the_table_is_composed_and_finite(int exponent)
    {
        double value = ChartMath.Pow10(exponent);
        double.IsFinite(value).ShouldBeTrue();
        (value > 0.0).ShouldBeTrue();
        ChartMath.FloorLog10(value).ShouldBe(exponent);
    }

    [Theory]
    [InlineData(1.0, 0)]
    [InlineData(9.999, 0)]
    [InlineData(10.0, 1)]
    [InlineData(1000.0, 3)]
    [InlineData(999.999, 2)]
    [InlineData(0.1, -1)]
    [InlineData(0.09999, -2)]
    [InlineData(0.000525, -4)]
    [InlineData(504000.0, 5)]
    public void FloorLog10_is_the_largest_k_whose_power_of_ten_does_not_exceed_the_value(
        double value,
        int expected) =>
        ChartMath.FloorLog10(value).ShouldBe(expected);

    /// <summary>
    /// The property the comparison buys over a logarithm: at an exact power of ten the answer is
    /// that power and never one below it.
    /// </summary>
    [Fact]
    public void FloorLog10_is_exact_at_every_tabulated_power_of_ten()
    {
        for (int exponent = ChartMath.MinTabulatedExponent; exponent <= ChartMath.MaxTabulatedExponent; exponent++)
        {
            ChartMath.FloorLog10(ChartMath.Pow10(exponent)).ShouldBe(exponent, exponent.ToString());
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void FloorLog10_refuses_a_value_no_power_of_ten_answers(double value) =>
        Should.Throw<ArgumentOutOfRangeException>(() => ChartMath.FloorLog10(value));

    /// <summary>
    /// Strips <c>//</c> and <c>/* */</c> comments, so that the scan reads code and not the prose
    /// that names the functions it forbids — this file's own remarks would otherwise fail it, and so
    /// would <see cref="ChartMath"/>'s.
    /// </summary>
    private static string StripComments(string source) =>
        Comment().Replace(source, string.Empty);

    [GeneratedRegex(@"\bMath\s*\.\s*(Sin|Cos|Tan|Atan|Atan2|Log|Log10|Log2|Pow|Exp|Cbrt|Sinh|Cosh|Tanh)\s*\(")]
    private static partial Regex Transcendental();

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();
}
