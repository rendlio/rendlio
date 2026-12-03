using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-01 §7's "no locale reads", pointed at FS-05 §1–§2's model read: every number a chart part
/// states is an <c>xsd:double</c> or an <c>xsd:int</c>, and neither spelling moves with the host
/// machine's culture (FS-00 §3 R4).
/// </summary>
/// <remarks>
/// <para><b>Why this is not covered by the rows beside it.</b> <c>ChartXml.Number</c>'s own remarks
/// say the read is invariant "because a <c>c:x</c> of <c>0.25</c> must not become 25 on a host whose
/// culture spells the decimal separator with a comma" — and nothing asserted it. A refactor that
/// dropped the <see cref="CultureInfo.InvariantCulture"/> argument would be green on this box, green
/// on the Linux runner, and wrong in every consumer process that did not opt out of globalization.
/// <c>Rendlio.Charts</c> is a library: it never gets to choose the ambient culture it runs under.</para>
/// <para><b>A clone of the invariant culture rather than <c>de-DE</c></b>, the reading
/// <c>Rendlio.Ir.Tests.IrCultureInvarianceTests</c> and
/// <c>Rendlio.Render.Pdf.Tests.HostileCulture</c> both take: <c>InvariantGlobalization</c> is
/// <see langword="true"/> repo-wide (<c>Directory.Build.props</c>) and this project does not opt out,
/// so a real culture name would collapse to the invariant one and every row here would assert
/// nothing. A clone needs no ICU data, is hostile in exactly the way that matters, and behaves
/// identically on this box and on the runner — so this suite adds no row-3 exposure to
/// <c>docs/DEVELOPMENT.md</c> §6's platform checklist.</para>
/// <para><b>Both halves are asserted, because either alone is vacuous.</b> The model read under the
/// hostile culture must equal the model read under the ambient one — and the ambient model must
/// carry the values the markup really states. Equality alone would pass if the two runs agreed on
/// nothing but nulls, which is precisely what a culture-sensitive parse produces: under a comma
/// decimal separator <c>double.TryParse("1234.5", NumberStyles.Float, …)</c> fails outright, since
/// <c>NumberStyles.Float</c> does not admit a group separator, and the point becomes blank rather
/// than wrong. The named values below are the control that keeps the equality honest.</para>
/// <para><b>Where this suite stops, and where the ladder's own row lives.</b> The DrawingML colour
/// ladder a chart's <c>c:spPr</c> reaches — <c>Rendlio.Ooxml.DrawingMlColors</c> — has a culture
/// surface of its own, but exactly one, and not the one its positive spellings suggest: the
/// <c>ST_Percentage</c> parse takes <c>NumberStyles.AllowLeadingSign</c>, which admits no group
/// separator but does read the <em>sign</em> through the culture it is handed. So
/// <c>a:lumMod val="60000"</c> and its siblings survive any culture at all, while a negative
/// <c>a:lumOff</c> — which <c>ST_Percentage</c> admits and the reader applies, unlike the
/// <c>ST_PositiveFixedPercentage</c> of <c>a:tint</c>/<c>a:shade</c> — does not. A row written
/// against the positive spelling was measured against a <c>CultureInfo.CurrentCulture</c> mutant of
/// that file, found to stay green, and removed as vacuous; the signed spelling is held instead by
/// <c>Rendlio.Ooxml.Tests.DrawingMlColorsTests.A_negative_percentage_transform_is_read_invariantly</c>,
/// which is red against that same mutant. What a chart owes the ladder beyond that is to reach it
/// with the workbook's theme in hand, and
/// <c>ChartReaderTests.A_themed_series_fill_resolves_through_the_theme_and_its_transforms</c> is
/// where that is held. Every row below was measured red against the same mutation applied to
/// <c>ChartXml</c>.</para>
/// </remarks>
public sealed class ChartModelCultureInvarianceTests
{
    /// <summary>A theme whose accent1 is the Office 2013+ one, for the transform row.</summary>
    private static readonly ResolvedTheme Theme = new(
        [
            Rgba.FromRgb(0x00_0000u),
            Rgba.FromRgb(0xFF_FFFFu),
            Rgba.FromRgb(0x44_546Au),
            Rgba.FromRgb(0xE7_E6E6u),
            Rgba.FromRgb(0x44_72C4u),
            null,
            null,
            null,
            null,
            null,
            null,
            null,
        ],
        null,
        null);

    /// <summary>
    /// One part holding every culture-sensitive hole FS-05 §1–§2 reads: fractional cached values in
    /// a <c>c:numCache</c>, the four <c>c:layout</c> fractions, an axis scale and major unit, a
    /// negative <c>c:overlap</c>, a negative <c>a:bodyPr/@rot</c>, a line width in EMU, a text size
    /// in hundredths of a point, and a themed colour whose <c>a:lumMod</c>/<c>a:lumOff</c> are
    /// percentages in thousandths.
    /// </summary>
    private const string EveryNumericHole = """
        <c:chart>
        <c:plotArea>
        <c:layout><c:manualLayout><c:layoutTarget val="inner"/>
        <c:xMode val="edge"/><c:x val="0.25"/><c:y val="0.125"/><c:w val="0.5"/><c:h val="0.375"/>
        </c:manualLayout></c:layout>
        <c:barChart>
        <c:gapWidth val="219"/><c:overlap val="-27"/>
        <c:ser>
        <c:spPr>
        <a:solidFill><a:schemeClr val="accent1">
        <a:lumMod val="60000"/><a:lumOff val="40000"/>
        </a:schemeClr></a:solidFill>
        <a:ln w="9525"><a:solidFill><a:srgbClr val="C00000"/></a:solidFill></a:ln>
        </c:spPr>
        <c:cat><c:strRef><c:strCache><c:ptCount val="2"/>
        <c:pt idx="0"><c:v>Jan</c:v></c:pt><c:pt idx="1"><c:v>Feb</c:v></c:pt>
        </c:strCache></c:strRef></c:cat>
        <c:val><c:numRef><c:numCache><c:formatCode>0.00</c:formatCode><c:ptCount val="3"/>
        <c:pt idx="0"><c:v>1234.5</c:v></c:pt>
        <c:pt idx="1"><c:v>-0.75</c:v></c:pt>
        <c:pt idx="2" formatCode="0.000"><c:v>6.02E2</c:v></c:pt>
        </c:numCache></c:numRef></c:val>
        </c:ser>
        </c:barChart>
        <c:valAx><c:axId val="1"/><c:scaling>
        <c:logBase val="10"/><c:max val="500.25"/><c:min val="-10.5"/>
        </c:scaling><c:majorUnit val="2.5"/></c:valAx>
        </c:plotArea>
        </c:chart>
        <c:txPr><a:bodyPr rot="-2700000"/>
        <a:p><a:pPr><a:defRPr sz="1197"/></a:pPr></a:p></c:txPr>
        """;

    [Fact]
    public void The_model_of_a_part_is_the_same_under_a_comma_decimal_culture()
    {
        ChartSpace ambient = ChartRun.Model(Wrap(EveryNumericHole), Theme).ShouldNotBeNull();
        ChartSpace hostile = HostileCulture.Run(
            () => ChartRun.Model(Wrap(EveryNumericHole), Theme).ShouldNotBeNull());

        // Serialised rather than compared as records, the reading
        // ChartReaderTests.Two_reads_of_one_part_yield_equal_models takes: ChartSpace holds its
        // plots and axes in IReadOnlyList members, and a record's generated Equals compares those
        // by REFERENCE — so two models that agree on nothing would still be unequal, and, worse,
        // a model whose every list had been emptied would compare equal to itself. A deep,
        // order-sensitive string compares every number in the part at once, including the ones no
        // row below names.
        Canonical(hostile).ShouldBe(Canonical(ambient));
    }

    [Fact]
    public void Every_fractional_number_a_part_states_survives_a_comma_decimal_culture()
    {
        // The control the equality row needs: two reads that both produced nothing would be equal
        // too, so the values themselves are named here, INSIDE the hostile culture.
        HostileCulture.Run(() =>
        {
            ChartSpace chart = ChartRun.Model(Wrap(EveryNumericHole), Theme).ShouldNotBeNull();

            // §4.5's four fractions. Under a culture-sensitive parse "0.25" is not a number at all
            // (NumberStyles.Float admits no group separator), so each of these would be null.
            chart.PlotArea.Layout.ShouldBe(
                new ManualLayout(LayoutTarget.Inner, 0.25, 0.125, 0.5, 0.375, LayoutMode.Edge, null, null, null));

            // §2's cached values, including the exponent form — AllowExponent is the other half of
            // NumberStyles.Float, and 'E' is not a digit in any culture.
            DataRef values = chart.PlotArea.Plots[0].Series[0].Values.ShouldNotBeNull();
            values.Points.Select(static point => point.Number).ShouldBe([1234.5, -0.75, 602.0]);

            // §5 step 8's scale and unit.
            ChartAxis axis = chart.PlotArea.Axes.ShouldHaveSingleItem();
            axis.Scaling.ShouldBe(new AxisScaling(-10.5, 500.25, 10.0, MaxMin: false));
            axis.MajorUnit.ShouldBe(2.5);

            // The two conversions FS-00 §6 makes here: EMU to points and hundredths of a point to
            // points. Both divide an integer the file states, so both carry the parse.
            chart.PlotArea.Plots[0].Series[0].Line.ShouldNotBeNull().WidthPt.ShouldBe(0.75);
            chart.TxPr.ShouldNotBeNull().SizePt.ShouldBe(11.97);
        });
    }

    [Fact]
    public void Every_signed_integer_a_part_states_survives_a_foreign_negative_sign()
    {
        // The hostile culture's negative sign is '!', so a culture-sensitive int.TryParse of "-27"
        // or "-2700000" fails and the model states nothing where the file stated a number. These
        // are the two places FS-05 §1-§2 reads a signed integer.
        HostileCulture.Run(() =>
        {
            ChartSpace chart = ChartRun.Model(Wrap(EveryNumericHole), Theme).ShouldNotBeNull();

            chart.PlotArea.Plots[0].Overlap.ShouldBe(-27);
            chart.PlotArea.Plots[0].GapWidth.ShouldBe(219);
            chart.TxPr.ShouldNotBeNull().RotationDeg.ShouldBe(-45.0);
        });
    }

    [Fact]
    public void A_cached_value_a_hostile_culture_would_accept_is_still_read_invariantly()
    {
        // The direction the rows above cannot reach: a spelling the INVARIANT culture rejects and
        // the ambient one accepts. Under a comma decimal separator "3,5" is three and a half; the
        // invariant read has to refuse it, or a chart would mean different things on two boxes.
        // §6's disposition for a c:v that is not a number is a blank point.
        HostileCulture.Run(() =>
        {
            DataRef values = ChartRun.Model(Wrap("""
                <c:plotArea><c:lineChart><c:ser><c:val><c:numRef><c:numCache>
                <c:ptCount val="2"/>
                <c:pt idx="0"><c:v>3,5</c:v></c:pt>
                <c:pt idx="1"><c:v>1.5</c:v></c:pt>
                </c:numCache></c:numRef></c:val></c:ser></c:lineChart></c:plotArea>
                """))
                .ShouldNotBeNull()
                .PlotArea.Plots[0].Series[0].Values.ShouldNotBeNull();

            values.Points.Select(static point => point.Number).ShouldBe([null, 1.5]);
        });
    }

    /// <summary>One model as a deep, order-sensitive string.</summary>
    /// <param name="chart">The model.</param>
    /// <returns>Its serialisation.</returns>
    /// <remarks>
    /// <see cref="System.Text.Json"/> writes numbers invariantly whatever the ambient culture, so
    /// the serialiser cannot itself be the thing that makes the two sides agree — it would have to
    /// leak the culture in the same direction as the reader, in the same places, to hide a
    /// divergence. The named-value rows beside this one close that gap outright.
    /// </remarks>
    private static string Canonical(ChartSpace chart) =>
        System.Text.Json.JsonSerializer.Serialize(chart);

    /// <summary>A whole chart part around <paramref name="body"/>, with both namespaces declared.</summary>
    /// <remarks>The same wrapper <see cref="ChartReaderTests"/> uses, and for the same reason.</remarks>
    private static string Wrap(string body)
    {
        string content = body.Contains("<c:chart>", StringComparison.Ordinal)
            ? body
            : $"<c:chart>{body}</c:chart>";

        return $"""
            <c:chartSpace xmlns:c="{ChartParts.ChartNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}">{content}</c:chartSpace>
            """;
    }
}
