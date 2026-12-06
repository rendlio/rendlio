using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-00 §3 R4: the translator is a pure function of its inputs, so the ambient culture may not
/// reach it. FS-01 §2.1.1's numbers are SVG's own grammar, whose decimal separator is a <c>'.'</c>
/// whatever the operating system thinks.
/// </summary>
/// <remarks>
/// <para><b>de-DE is the one that makes it falsifiable.</b> Its decimal separator is a comma and
/// its group separator is a full stop, so a parse that read the current culture would take
/// <c>"0.5"</c> as five tenths of nothing — five — and place every coordinate ten times too far
/// out. <b>tr-TR</b> is the second, for the keyword comparisons: the dotted/dotless i pair is what
/// separates an ordinal fold from a culture-aware one, and <c>"LIME"</c>, <c>"MITER"</c> and
/// <c>"INHERIT"</c> all carry an I.</para>
/// <para><b>The probe must not cache.</b> Every case below translates the same source afresh
/// inside each culture; a helper that memoised the first answer would make the whole suite a
/// tautology, since the second culture would never reach the parser at all.</para>
/// </remarks>
public sealed class SvgCultureInvarianceTests
{
    private const string Source = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
          <style>.MsftOfcThm_Accent1_lumMod_60_lumOff_40_Fill{fill:#123456}</style>
          <g transform="translate(1.5,2.5) scale(1.25) rotate(37.5)" opacity="0.75">
            <path d="M.5.5C1.5 2.5 3.5 4.5 5.5 6.5A2.5 1.5 30.5 0 1 9.5 9.5Z"
                  fill="rgb(12.5%, 25%, 50%)" fill-opacity="0.125" fill-rule="evenodd"/>
            <ellipse cx="50.5" cy="50.5" rx="20.25" ry="10.75"
                     class="MsftOfcThm_Accent1_lumMod_60_lumOff_40_Fill"/>
            <rect x="1.5" y="1.5" width="10.5" height="20.5" rx="2.5"
                  stroke="LIME" stroke-width="1.5" stroke-miterlimit="10"
                  stroke-linejoin="MITER" stroke-dasharray="1.5 2.5" stroke-dashoffset="4"/>
          </g>
        </svg>
        """;

    /// <summary>
    /// A self-check on the rig: the two cultures really do differ here, so a green run below is
    /// evidence rather than a repo-wide <c>InvariantGlobalization</c> making both the invariant one.
    /// </summary>
    [Fact]
    public void The_cultures_this_suite_forces_really_are_different()
    {
        var german = new CultureInfo("de-DE");
        var turkish = new CultureInfo("tr-TR");

        german.NumberFormat.NumberDecimalSeparator.ShouldBe(
            ",",
            "de-DE must have a comma decimal separator, or the number half of this suite asserts "
                + "nothing. This project opts out of InvariantGlobalization for exactly that reason.");

        "LIME".ToLower(turkish).ShouldBe(
            "lıme",
            "tr-TR must lower I to a dotless i, or the keyword half of this suite asserts nothing.");
    }

    /// <summary>The whole translation is byte-for-byte the same under every culture.</summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("el-GR")]
    public void The_translation_is_the_same_in_every_culture(string culture)
    {
        SvgTranslation invariant = In(CultureInfo.InvariantCulture, () => SvgHarness.Translate(Source, theme: SvgHarness.Theme()));
        SvgTranslation other = In(new CultureInfo(culture), () => SvgHarness.Translate(Source, theme: SvgHarness.Theme()));

        other.Outcome.ShouldBe(invariant.Outcome);
        other.Findings.ShouldBe(invariant.Findings);
        Describe(other).ShouldBe(
            Describe(invariant),
            $"The translator read {culture} somewhere. FS-00 §3 R4 makes the output a function of "
                + "the part bytes and the theme alone.");
    }

    /// <summary>
    /// And the numbers really were read, rather than every culture agreeing on nothing: the source
    /// above uses a fractional coordinate in every construct that takes one.
    /// </summary>
    [Fact]
    public void The_probe_actually_carries_fractional_numbers()
    {
        SvgTranslation translation = SvgHarness.Translate(Source, theme: SvgHarness.Theme());

        translation.Ops.OfType<IrFillPathOp>().ShouldNotBeEmpty();
        translation.Ops
            .OfType<IrFillPathOp>()
            .SelectMany(op => op.Path)
            .SelectMany(segment => segment.Args)
            .ShouldContain(
                value => value != Math.Floor(value),
                "a probe whose every coordinate happened to be integral would pass under a culture "
                    + "that could not read a decimal separator at all.");
    }

    private static string Describe(SvgTranslation translation)
    {
        var text = new System.Text.StringBuilder();

        foreach (IrOp op in translation.Ops)
        {
            text.Append(op.Op).Append(':');

            switch (op)
            {
                case IrClipRectOp clip:
                    text.Append(CultureInfo.InvariantCulture, $"{clip.Rect}");
                    break;

                case IrFillPathOp fill:
                    text.Append(CultureInfo.InvariantCulture, $"{fill.Rgba:X8}/{fill.FillRule}/");
                    Append(text, fill.Path);
                    break;

                case IrStrokePathOp stroke:
                    text.Append(CultureInfo.InvariantCulture, $"{stroke.Rgba:X8}/{stroke.WidthPt:R}/{stroke.Cap}/{stroke.Join}/");
                    text.AppendJoin(',', (stroke.Dash ?? []).Select(d => d.ToString("R", CultureInfo.InvariantCulture)));
                    text.Append('/');
                    Append(text, stroke.Path);
                    break;

                default:
                    break;
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static void Append(System.Text.StringBuilder text, IReadOnlyList<IrPathSeg> path)
    {
        foreach (IrPathSeg segment in path)
        {
            text.Append(segment.Cmd);
            foreach (double value in segment.Args)
            {
                text.Append(' ').Append(value.ToString("R", CultureInfo.InvariantCulture));
            }
        }
    }

    private static T In<T>(CultureInfo culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo previousUi = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }
}
