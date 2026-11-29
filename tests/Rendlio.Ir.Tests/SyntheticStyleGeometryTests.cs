using System.Globalization;

namespace Rendlio.Ir.Tests;

/// <summary>
/// <see cref="SyntheticStyleGeometry"/> against FS-06 §14, the section whose two numbers it holds,
/// and against the two FS-07 back-ends that have to spend them identically.
/// </summary>
/// <remarks>
/// <para>
/// Sited here rather than in either emitter's suite for the reason <see cref="EmitterStrokeState"/>
/// is sited here: <c>Rendlio.Render.Pdf</c> and <c>Rendlio.Render.Png</c> are siblings that cannot
/// see each other (FS-00 §3 R1), so a test in one of them could only ever pin one side of the
/// equality FS-06 §14 asserts.
/// </para>
/// <para>
/// <b>Nothing here retypes a constant and calls it an assertion.</b> Both numbers are read out of
/// FS-06's own prose and parsed, so the spec is the oracle and a constant edited away from it
/// reddens; the shear is additionally checked against <c>tan(12°)</c> computed at run time, which
/// catches the one failure a spec-text comparison cannot — the FS and the constant agreeing on a
/// number that is not the tangent they both claim it is.
/// </para>
/// </remarks>
public sealed class SyntheticStyleGeometryTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";

    private const string Fs07 = "docs/FS/FS-07-pdf-png-output.md";

    private const string Source = "src/Rendlio.Ir/SyntheticStyle.cs";

    [Fact]
    public void The_shear_is_the_nearest_double_to_the_expansion_section_14_2_prints()
    {
        // FS-06 §14.2's code fence carries the shear to 30 significant digits. .NET's decimal→binary
        // conversion is correctly rounded, so parsing that expansion yields exactly the nearest
        // double to it — which is what §14.2 says the constant is. An edited digit on either side
        // parts the two.
        string printed = Single(
            Lines(Fs06).Where(static line => line.StartsWith("shear = tan(12°) = ", StringComparison.Ordinal)),
            "FS-06 §14.2's shear line");

        string expansion = printed["shear = tan(12°) = ".Length..]
            .Split("//", StringSplitOptions.None)[0]
            .Trim()
            .TrimEnd('…');

        // Guard the guard: a truncated expansion would round to the same double for the wrong
        // reason, so the digits the FS prints have to outnumber a double's 17.
        Assert.True(
            expansion.Length - "0.".Length >= 25,
            $"FS-06 §14.2 should print the shear to well past binary64's precision; it printed '{expansion}'.");

        Assert.Equal(
            SyntheticStyleGeometry.ObliqueShear,
            double.Parse(expansion, CultureInfo.InvariantCulture));

        // And the expansion is the one the constant's own remarks quote, so the two places a reader
        // meets the digits cannot drift apart.
        Assert.Contains(expansion, Text(Source), StringComparison.Ordinal);
    }

    [Fact]
    public void The_shear_really_is_the_tangent_of_the_degrees_beside_it()
    {
        // The check FS-06 §14.2's expansion cannot make on its own: that the number both it and the
        // constant carry is the tangent of the angle they claim. Computed here with the host's own
        // libm, which is exactly what the constant exists to keep OUT of the rendering path — a few
        // ulps of host variation is fine for an assertion and is not fine for a glyph outline
        // (FS-00 §3 R4).
        double hosts = Math.Tan(SyntheticStyleGeometry.ObliqueDegrees * Math.PI / 180.0);

        Assert.Equal(SyntheticStyleGeometry.ObliqueShear, hosts, 15);
        Assert.Equal(12.0, SyntheticStyleGeometry.ObliqueDegrees);
    }

    [Fact]
    public void The_shear_is_a_literal_and_no_transcendental_is_evaluated_to_reach_it()
    {
        // FS-06 §14.2: "a pinned decimal literal, not `tan` of anything". Neither the BCL nor IEEE
        // 754 requires a transcendental to be correctly rounded, so a `Math.Tan` here would be one
        // ulp of win-x64/linux-x64 divergence in every sheared outline — the defect FS-07 §8's
        // cross-platform compare would eventually catch, a long way from its cause.
        //
        // Comments are stripped first, because the constant's own remarks name `Math.Tan` in order
        // to say that it is not used — the sentence this assertion is enforcing. Scanning the raw
        // file would make the documentation of the rule violate it.
        string code = string.Join(
            '\n',
            Lines(Source).Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

        Assert.DoesNotContain("Math.Tan", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Math.PI", code, StringComparison.Ordinal);

        // And the constant is reached by a literal: the declaration carries digits, not a call.
        Assert.Contains(
            "public const double ObliqueShear = 0.",
            code,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_stroke_fraction_is_the_one_section_14_1_prints()
    {
        string printed = Single(
            Lines(Fs06).Where(static line => line.StartsWith("strokeWidthPt = sizePt / ", StringComparison.Ordinal)),
            "FS-06 §14.1's stroke-width line");

        string divisor = printed["strokeWidthPt = sizePt / ".Length..]
            .Split("//", StringSplitOptions.None)[0]
            .Trim();

        Assert.Equal(
            SyntheticStyleGeometry.BoldStrokeEmFraction,
            1.0 / double.Parse(divisor, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(11.0, 0.34375)]
    [InlineData(24.0, 0.75)]
    [InlineData(8.0, 0.25)]
    public void The_stroke_width_is_the_runs_own_size_over_that_divisor(double sizePt, double expected)
    {
        // The two fixture sizes and one below them. A divisor that is a power of two makes every one
        // of these exact in binary64, so the equality is the arithmetic and not a tolerance — and a
        // back-end that fixed the width, or took it off anything but the run's own size, gives one
        // number for all three rows.
        Assert.Equal(expected, SyntheticStyleGeometry.BoldStrokeWidthPt(sizePt));
    }

    [Fact]
    public void The_cap_and_the_join_are_the_round_pair_both_back_ends_are_told_to_lay_down()
    {
        Assert.Equal(IrLineCap.Round, SyntheticStyleGeometry.BoldStrokeCap);
        Assert.Equal(IrLineJoin.Round, SyntheticStyleGeometry.BoldStrokeJoin);

        // FS-06 §14.1 names them, and names them together with the reason a miter is wrong here.
        string section = Text(Fs06);
        Assert.Contains("**round** cap and a **round** join", section, StringComparison.Ordinal);
        Assert.Contains("`BoldStrokeCap`, `BoldStrokeJoin`", section, StringComparison.Ordinal);

        // And both FS-07 back-ends are told to spend them, each in its own vocabulary — the binding
        // that makes one shared pair the right shape rather than two independently correct copies.
        string raster = Text(Fs07);
        Assert.Contains("`StrokeCap`/`StrokeJoin` from §14.1's two constants", raster, StringComparison.Ordinal);
        Assert.Contains("FS-06 §14.1's `BoldStrokeCap` and", raster, StringComparison.Ordinal);
    }

    [Fact]
    public void The_two_numbers_are_spelled_in_this_type_and_nowhere_else_in_the_engine()
    {
        // FS-06 OPEN-21's promise: both constants are provisional, so a re-measurement has to have
        // one place to move them. A back-end that inlined `/ 32` or the shear's digits would leave
        // that promise false and the two fronts free to drift apart afterwards.
        string[] engine =
        [
            .. Directory.EnumerateFiles(
                Goldens.ResolveRepositoryPath("src"),
                "*.cs",
                SearchOption.AllDirectories),
        ];

        Assert.NotEmpty(engine);

        foreach (string file in engine.Where(static path =>
            !path.EndsWith("SyntheticStyle.cs", StringComparison.Ordinal)))
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("0.21255656167002213", text, StringComparison.Ordinal);
            Assert.DoesNotContain("1.0 / 32.0", text, StringComparison.Ordinal);
        }
    }

    private static string Text(string relativePath) => System.Text.Encoding.UTF8.GetString(
        File.ReadAllBytes(Goldens.ResolveRepositoryPath(relativePath)));

    private static string[] Lines(string relativePath) => Text(relativePath).Split('\n');

    private static string Single(IEnumerable<string> candidates, string what)
    {
        string[] found = [.. candidates];
        Assert.True(found.Length == 1, $"expected exactly one {what}, found {found.Length}.");
        return found[0];
    }
}
