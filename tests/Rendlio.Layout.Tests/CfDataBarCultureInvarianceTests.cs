using System.Globalization;
using System.Text;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-00 §3 R4 over FS-04 §5.9: neither the bounds §4 resolves for a bar, nor the geometry §5.9
/// builds from them, nor the sixteen band colours move with the host's ambient culture.
/// </summary>
/// <remarks>
/// <para><b>The gap this file closes.</b>
/// <c>CfEvaluatorTests.Evaluating_under_any_current_culture_changes_nothing</c> sweeps
/// <see cref="CfFixtureNames.All"/>, which both data-bar fixtures are now in — but its description
/// stops at <em>which</em> rule took a cell's slot and the value it took it for. Everything §5.9
/// added is outside it: <see cref="CfDataBarPlan.BarMin"/> and <see cref="CfDataBarPlan.BarMax"/>
/// are members that sweep never reads, and the geometry is not on
/// <see cref="CfResolvedFacets"/> at all — it is built from the plan plus an interior size FS-03
/// owns, so no fixture-level description can reach it.</para>
/// <para><b>Why a data bar is worth pressing on this.</b> §5.9 is the first section of FS-04 whose
/// output is a set of <em>numbers</em> rather than a match, a claim or a colour lookup: five
/// coordinates and sixteen colours per cell, all of them doubles arriving from a decimal in the
/// file. de-DE is what makes the claim falsifiable — it reads and writes a decimal comma, so a
/// `double.Parse`, a `ToString` or a `string.Format` anywhere between the cached value and the
/// band edge shows up here as a different number rather than as a differently-spelt one. tr-TR
/// and ar-SA are carried for the reasons <see cref="CfTwinMergeCultureInvarianceTests"/> gives:
/// a casing table that parts <c>i</c> from <c>I</c>, and a digit shape that is not ASCII.</para>
/// <para>The assertions compare a culture-scoped run against the <em>invariant</em> one rather than
/// against written-out numbers, so this file states one thing — "the culture changes nothing" — and
/// never a second copy of §5.9's formulas. <see cref="CfDataBarTests"/> and
/// <see cref="DataBarClassicFixtureTests"/> own those.</para>
/// </remarks>
public sealed class CfDataBarCultureInvarianceTests
{
    /// <summary>The interior width every geometry here is built for — <c>DataBarClassicFixtureTests</c>'.</summary>
    private const double Usable = 132.6;

    /// <summary>The interior height <c>CF/data-bar-x14</c>'s rows have — <c>DataBarX14FixtureTests</c>'.</summary>
    private const double X14InteriorHeight = 15;

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_committed_workbooks_geometry_is_the_same_under_any_current_culture(string culture)
    {
        // Parse, evaluate, resolve §4's bounds and build fourteen geometries, all inside the
        // culture — so a host reaching any stage of that chain moves a coordinate or a channel and
        // the whole description differs.
        string invariant = Describe();

        InCulture(culture, () => Describe().ShouldBe(invariant));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_sections_arithmetic_answers_the_same_under_any_current_culture(string culture)
    {
        // The pure functions on their own, at values whose decimal expansion is not exact: u(v)'s
        // clamp and division, p(v)'s two-step percentage, the tip's blend toward white and one
        // interior band. Stated apart from the fixture because these are the members the x14 child
        // reuses, and it will reach them with bounds no committed workbook states.
        double fraction = CfDataBar.Fraction(37.5, -100, 100);
        double length = CfDataBar.Length(10, 90, fraction, Usable);
        Rgba tip = CfDataBar.GradientTip(Rgba.FromRgb(5, 25, 51));
        Rgba band = CfDataBar.BandFill(Rgba.FromRgb(0x00_00FFu), 7);

        InCulture(culture, () =>
        {
            CfDataBar.Fraction(37.5, -100, 100).ShouldBe(fraction);
            CfDataBar.Length(10, 90, fraction, Usable).ShouldBe(length);
            CfDataBar.GradientTip(Rgba.FromRgb(5, 25, 51)).ShouldBe(tip);
            CfDataBar.BandFill(Rgba.FromRgb(0x00_00FFu), 7).ShouldBe(band);
        });
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_x14_workbooks_geometry_is_the_same_under_any_current_culture(string culture)
    {
        // The sweep above cannot reach §5.9's x14 half at all. CF/data-bar-classic is twinless, so
        // every bar in it renders through `none`: its description's `axis` and `outline` fields are
        // "-" on every row, and no coordinate in it has been through a mirror. CF/data-bar-x14 is
        // the workbook where an axis x, an axis colour, an outline colour, a mirrored coordinate
        // and the negative-fill ladder actually appear — every one of them a double or a channel
        // reached through x14 attributes FS-01 parses, which is the chain a decimal comma has to
        // cross before §5.9 ever sees a number.
        string invariant = DescribeX14();

        InCulture(culture, () => DescribeX14().ShouldBe(invariant));
    }

    [Fact]
    public void The_x14_sweep_reaches_the_fields_the_classic_one_leaves_empty()
    {
        // The control for the theory above, and the reason it is a second sweep rather than another
        // fixture name in the first: without it the x14 arm could describe fourteen bars whose axis
        // and outline were both absent and pass for the same empty reason the classic arm does.
        // Stated over the geometries rather than as a substring of the description, so it keeps its
        // meaning if the description's spelling ever changes.
        var cells = X14Cells().ToList();

        cells.Count(static cell => cell.Geometry.Axis is not null).ShouldBeGreaterThan(0);
        cells.Count(static cell => cell.Geometry.Outline is not null).ShouldBeGreaterThan(0);
        cells.Count(static cell => cell.Plan.Bar.Direction == DataBarDirection.RightToLeft)
            .ShouldBeGreaterThan(0);

        // And the classic workbook has none of the three, which is what makes the arm above the
        // only place these fields are ever non-empty under a culture.
        foreach (object?[] row in DataBarClassicFixtureTests.Cells)
        {
            string reference = (string)row[0]!;
            CfDataBarPlan plan = CfRun.Of(CfFixtureNames.DataBarClassic).At(reference).DataBar.ShouldNotBeNull();
            CfDataBarGeometry geometry = CfDataBar.Build(plan, Usable, (double)row[2]!);

            geometry.Axis.ShouldBeNull(reference);
            geometry.Outline.ShouldBeNull(reference);
            plan.Bar.Direction.ShouldNotBe(DataBarDirection.RightToLeft, reference);
        }
    }

    [Fact]
    public void The_culture_control_shows_the_host_really_reads_a_decimal_comma()
    {
        // Without this, the theories above could pass on a host where setting the culture does
        // nothing at all — which is what happens under InvariantGlobalization, and why this project
        // opts out of it. de-DE is the arm that matters for a section whose output is numbers, so
        // it is the arm the control is taken on.
        InCulture("de-DE", static () =>
        {
            13.26.ToString(CultureInfo.CurrentCulture).ShouldBe("13,26");
            double.Parse("13,26", CultureInfo.CurrentCulture).ShouldBe(13.26);
        });
    }

    /// <summary>Runs <paramref name="body"/> with <paramref name="culture"/> current, then restores.</summary>
    private static void InCulture(string culture, Action body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// Every data cell of <c>CF/data-bar-classic</c>: §4's bounds, §5.9's five coordinates and the
    /// sixteen band colours, written with an explicit invariant format so the description itself
    /// can never be the thing that varies.
    /// </summary>
    private static string Describe()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.DataBarClassic);
        var text = new StringBuilder();

        foreach (object?[] row in DataBarClassicFixtureTests.Cells)
        {
            string reference = (string)row[0]!;
            CfDataBarPlan plan = run.At(reference).DataBar.ShouldNotBeNull();
            CfDataBarGeometry geometry = CfDataBar.Build(plan, Usable, (double)row[2]!);

            text.Append(CultureInfo.InvariantCulture, $"{reference} v={Round(plan.Value)} ");
            text.Append(CultureInfo.InvariantCulture, $"min={Round(plan.BarMin)} max={Round(plan.BarMax)} ");
            text.Append(CultureInfo.InvariantCulture, $"start={Round(geometry.Start)} end={Round(geometry.End)} ");
            text.Append(CultureInfo.InvariantCulture, $"top={Round(geometry.Top)} bottom={Round(geometry.Bottom)} ");
            text.Append(
                CultureInfo.InvariantCulture,
                $"axis={(geometry.Axis is CfBarAxis at ? Round(at.X) + "/" + at.Color : "-")} ");
            text.Append(CultureInfo.InvariantCulture, $"outline={geometry.Outline?.ToString() ?? "-"} ");

            foreach (CfBarBand band in geometry.Bands)
            {
                text.Append(CultureInfo.InvariantCulture, $"[{Round(band.Left)},{Round(band.Right)},{band.Fill}]");
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>
    /// Every data cell of <c>CF/data-bar-x14</c>, as the plan §4 resolved and the geometry §5.9
    /// builds from it at that fixture's own interior dimensions.
    /// </summary>
    private static IEnumerable<(string Reference, CfDataBarPlan Plan, CfDataBarGeometry Geometry)> X14Cells()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.DataBarX14);

        foreach (object?[] row in DataBarX14FixtureTests.Cells)
        {
            string reference = (string)row[0]!;
            CfDataBarPlan plan = run.At(reference).DataBar.ShouldNotBeNull(reference);

            yield return (reference, plan, CfDataBar.Build(plan, Usable, X14InteriorHeight));
        }
    }

    /// <summary>
    /// <see cref="Describe"/>'s description over <see cref="X14Cells"/> — the same fields, so that
    /// the two sweeps differ in the workbook they read and in nothing else.
    /// </summary>
    private static string DescribeX14()
    {
        var text = new StringBuilder();

        foreach ((string reference, CfDataBarPlan plan, CfDataBarGeometry geometry) in X14Cells())
        {
            text.Append(CultureInfo.InvariantCulture, $"{reference} v={Round(plan.Value)} ");
            text.Append(CultureInfo.InvariantCulture, $"min={Round(plan.BarMin)} max={Round(plan.BarMax)} ");
            text.Append(CultureInfo.InvariantCulture, $"start={Round(geometry.Start)} end={Round(geometry.End)} ");
            text.Append(CultureInfo.InvariantCulture, $"top={Round(geometry.Top)} bottom={Round(geometry.Bottom)} ");
            text.Append(
                CultureInfo.InvariantCulture,
                $"axis={(geometry.Axis is CfBarAxis at ? Round(at.X) + "/" + at.Color : "-")} ");
            text.Append(CultureInfo.InvariantCulture, $"outline={geometry.Outline?.ToString() ?? "-"} ");

            foreach (CfBarBand band in geometry.Bands)
            {
                text.Append(CultureInfo.InvariantCulture, $"[{Round(band.Left)},{Round(band.Right)},{band.Fill}]");
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>A double at full precision, culture-free (FS-00 §3 R4).</summary>
    private static string Round(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
