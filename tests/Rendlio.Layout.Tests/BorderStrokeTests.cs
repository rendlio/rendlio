using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="BorderStroke"/> read back out of the FS-03 §9.2 sentence that states it.
/// </summary>
/// <remarks>
/// <para>
/// Every number in that section is provisional under FS-03 OPEN-10 — the section heads itself
/// "provisional dash arrays" — so these tests are not asserting that the arrays are <em>right</em>;
/// nobody knows that until the rig has sampled Excel. They assert that the arrays are the ones
/// FS-03 currently publishes, which is the only thing that can be checked and the one thing a
/// nudged value would break.
/// </para>
/// <para>
/// So each array is parsed out of the document. A change that moves a dash length without moving
/// §9.2's prose fails; so does an FS edit whose code has not followed; and the measurement that
/// closes OPEN-10 lands as one change to both, which is what §9.2 asks for.
/// </para>
/// </remarks>
public sealed class BorderStrokeTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>§9.2's width table: <c>1 px = 0.75 pt</c>.</summary>
    private static readonly Regex Width = new(@"(?<px>[0-9]+) px = (?<pt>[0-9.]+) pt", RegexOptions.None);

    /// <summary>§9.2's dash arrays: <c>`dashed` [2.25, 0.75]</c>.</summary>
    private static readonly Regex DashArray = new(
        @"`(?<style>[A-Za-z]+)` \[(?<values>[0-9., ]+)\]",
        RegexOptions.None);

    [Fact]
    public void The_three_widths_are_the_ones_section_9_2_prints_and_the_weight_class_picks_them()
    {
        // §9.2 states three widths against §9.1's three weight classes and does not spell the
        // pairing per style, so the pairing is asserted rather than the fourteen numbers: every
        // rank-1 style is 0.75 pt, every rank-2 style 1.5, and `thick` — the one 3 px style that is
        // not `double` — 2.25.
        MatchCollection widths = Width.Matches(Section("### 9.2 ", "### 9.3 "));
        widths.Count.ShouldBe(3);

        var byClass = widths.ToDictionary(
            static match => int.Parse(match.Groups["px"].Value, CultureInfo.InvariantCulture),
            static match => double.Parse(match.Groups["pt"].Value, CultureInfo.InvariantCulture));

        byClass.Keys.Order().ShouldBe([1, 2, 3]);
        byClass[1].ShouldBe(BorderStroke.OnePixelPt);
        byClass[2].ShouldBe(BorderStroke.TwoPixelsPt);
        byClass[3].ShouldBe(BorderStroke.ThreePixelsPt);

        foreach (BorderRankRow row in BorderPrecedence.Table.Where(static row => row.Style != BorderStyle.None))
        {
            // `double` is the one style whose drawn width is not its weight class: §9.1 calls it
            // "3 px total (1-1-1)" and §9.2 draws it as two 1 px lines.
            double expected = row.Style == BorderStyle.Double
                ? byClass[1]
                : byClass[row.WeightPx];

            BorderStroke.WidthPt(row.Style).ShouldBe(expected, row.Style.ToString());
        }

        BorderStroke.WidthPt(BorderStyle.None).ShouldBe(0.0, "rank 0 never draws");
    }

    [Fact]
    public void Double_is_two_one_pixel_lines_at_the_offsets_section_9_2_states()
    {
        string section = Section("### 9.2 ", "### 9.3 ");

        Match pair = Regex.Match(
            section,
            @"two (?<line>[0-9.]+) pt lines with a (?<gap>[0-9.]+) pt gap",
            RegexOptions.None);
        pair.Success.ShouldBeTrue();

        Match offsets = Regex.Match(section, @"offsets ±(?<offset>[0-9.]+) pt", RegexOptions.None);
        offsets.Success.ShouldBeTrue();

        double line = Number(pair.Groups["line"].Value);
        double gap = Number(pair.Groups["gap"].Value);
        double offset = Number(offsets.Groups["offset"].Value);

        BorderStroke.WidthPt(BorderStyle.Double).ShouldBe(line);
        BorderStroke.DoubleOffsetPt.ShouldBe(offset);
        BorderStroke.Offsets(BorderStyle.Double).ShouldBe([-offset, offset]);
        BorderStroke.Dash(BorderStyle.Double).ShouldBeNull("§9.2 states two solid lines");

        // The two sentences have to agree with each other: two lines of `line` pt at ∓offset and
        // ±offset span `line + gap + line`, which is §9.1's own "3 px total (1-1-1)" for `double`.
        double span = (offset + (line / 2.0)) - (-offset - (line / 2.0));
        span.ShouldBe(line + gap + line, tolerance: 1e-9);
        span.ShouldBe(
            BorderPrecedence.WeightPx(BorderStyle.Double) * BorderStroke.OnePixelPt,
            tolerance: 1e-9);
    }

    [Fact]
    public void Every_other_style_draws_one_line_on_the_edge()
    {
        foreach (BorderStyle style in Enum.GetValues<BorderStyle>().Where(static style => style != BorderStyle.Double))
        {
            BorderStroke.Offsets(style).ShouldBe([0.0], style.ToString());
        }
    }

    [Fact]
    public void The_five_dash_arrays_are_the_ones_section_9_2_lists()
    {
        MatchCollection arrays = DashArray.Matches(Section("### 9.2 ", "### 9.3 "));

        // dashed, dotted, hair, dashDot, dashDotDot — the five §9.2 spells out. The medium variants
        // and slantDashDot are stated by reference to these, which the next test reads.
        arrays.Count.ShouldBe(5);

        var stated = arrays.ToDictionary(
            static match => match.Groups["style"].Value,
            static match => Values(match.Groups["values"].Value),
            StringComparer.Ordinal);

        stated.Keys.Order(StringComparer.Ordinal).ShouldBe(
            ["dashDot", "dashDotDot", "dashed", "dotted", "hair"]);

        BorderStroke.Dash(BorderStyle.Dashed).ShouldBe(stated["dashed"]);
        BorderStroke.Dash(BorderStyle.Dotted).ShouldBe(stated["dotted"]);
        BorderStroke.Dash(BorderStyle.Hair).ShouldBe(stated["hair"]);
        BorderStroke.Dash(BorderStyle.DashDot).ShouldBe(stated["dashDot"]);
        BorderStroke.Dash(BorderStyle.DashDotDot).ShouldBe(stated["dashDotDot"]);
    }

    [Fact]
    public void The_medium_variants_and_slantDashDot_reuse_the_arrays_section_9_2_points_them_at()
    {
        string section = Section("### 9.2 ", "### 9.3 ");
        section.ShouldContain("medium variants use the same arrays at 1.5 pt width");
        section.ShouldContain("`slantDashDot` uses the `dashDot` array");

        BorderStroke.Dash(BorderStyle.MediumDashed).ShouldBe(BorderStroke.Dash(BorderStyle.Dashed)!);
        BorderStroke.Dash(BorderStyle.MediumDashDot).ShouldBe(BorderStroke.Dash(BorderStyle.DashDot)!);
        BorderStroke.Dash(BorderStyle.MediumDashDotDot).ShouldBe(BorderStroke.Dash(BorderStyle.DashDotDot)!);
        BorderStroke.Dash(BorderStyle.SlantDashDot).ShouldBe(BorderStroke.Dash(BorderStyle.DashDot)!);

        // "at 1.5 pt width" — the reuse is of the array and not of the width.
        BorderStroke.WidthPt(BorderStyle.MediumDashed).ShouldBe(BorderStroke.TwoPixelsPt);
        BorderStroke.WidthPt(BorderStyle.MediumDashDot).ShouldBe(BorderStroke.TwoPixelsPt);
        BorderStroke.WidthPt(BorderStyle.MediumDashDotDot).ShouldBe(BorderStroke.TwoPixelsPt);
        BorderStroke.WidthPt(BorderStyle.SlantDashDot).ShouldBe(BorderStroke.TwoPixelsPt);
        BorderStroke.WidthPt(BorderStyle.Dashed).ShouldBe(BorderStroke.OnePixelPt);
    }

    [Fact]
    public void The_four_solid_styles_carry_no_dash_array_at_all()
    {
        // FS-08 §3.1 and §7: `dash` absent means solid, and an empty array in its place is an
        // `EmptyDash` validation error. So "no dash" has to be null and not [].
        foreach (BorderStyle style in (BorderStyle[])
            [BorderStyle.None, BorderStyle.Thin, BorderStyle.Medium, BorderStyle.Thick, BorderStyle.Double])
        {
            BorderStroke.Dash(style).ShouldBeNull(style.ToString());
        }

        foreach (BorderStyle style in Enum.GetValues<BorderStyle>())
        {
            BorderStroke.Dash(style)?.Count.ShouldNotBe(0, style.ToString());
        }
    }

    [Fact]
    public void SlantDashDot_is_the_one_style_whose_own_appearance_is_not_reproduced()
    {
        // §9.2 states the approximation for exactly one style, so the predicate must single out
        // exactly one — a second would report a deviation the FS does not admit, and none would
        // hide the one it does.
        Section("### 9.2 ", "### 9.3 ").ShouldContain("approximation recorded per occurrence as `approximated`");

        Enum.GetValues<BorderStyle>()
            .Where(static style => !BorderStroke.ReproducesItsStyleFaithfully(style))
            .ShouldBe([BorderStyle.SlantDashDot]);
    }

    [Fact]
    public void The_dash_arrays_cannot_be_written_through_by_a_consumer()
    {
        // One array instance per style reaches every IrLineOp that style produces, and IrLineOp is
        // public surface: a consumer that cast the list back to double[] and wrote to it would
        // rewrite every border of that style in the document.
        foreach (BorderStyle style in Enum.GetValues<BorderStyle>())
        {
            (BorderStroke.Dash(style) as double[]).ShouldBeNull(style.ToString());
            (BorderStroke.Offsets(style) as double[]).ShouldBeNull(style.ToString());
        }
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static double[] Values(string list) =>
    [
        .. list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(Number),
    ];

    private static string Section(string from, string to)
    {
        string document = RepoPaths.Text(Fs03);
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
