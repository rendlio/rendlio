using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="BorderPrecedence"/> read back out of the FS-03 §9.1 table that states it.
/// </summary>
/// <remarks>
/// <para>
/// The direction is the one <see cref="LayoutConstantsTests"/> takes and for the same reason: §9.1
/// says its own order is "normative for determinism" and that "its match to Excel is verified by
/// OPEN-9", so nobody yet knows whether the order is <em>right</em> — only that it is what the
/// document publishes. A rank nudged to make the fixture's golden look better is exactly the failure
/// CONTRIBUTING.md's first hard rule forbids, and it would otherwise leave no trace, because the golden
/// would agree with the nudge.
/// </para>
/// <para>
/// So the table is parsed out of the document rather than duplicated here. A change that reorders a
/// rank without moving FS-03's table fails; so does an FS edit whose code has not followed; and a
/// measurement that legitimately closes OPEN-9 lands as one change to both.
/// </para>
/// </remarks>
public sealed class BorderPrecedenceTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>A row of §9.1's table: <c>| rank | `style` | weight class |</c>.</summary>
    private static readonly Regex TableRow = new(
        @"^\|\s*(?<rank>[0-9]+)\s*\|\s*`(?<style>[A-Za-z]+)`\s*\|(?<weight>[^|]*)\|",
        RegexOptions.Multiline);

    [Fact]
    public void The_rank_table_is_the_fourteen_rows_section_9_1_prints()
    {
        MatchCollection rows = TableRow.Matches(Section("### 9.1 ", "### 9.2 "));

        rows.Count.ShouldBe(14, "FS-03 §9.1 declares one row per ST_BorderStyle value.");
        BorderPrecedence.Table.Select(static row => (row.Rank, Token(row.Style), row.WeightPx)).ShouldBe(
            rows.Select(static row => (
                int.Parse(row.Groups["rank"].Value, CultureInfo.InvariantCulture),
                row.Groups["style"].Value,
                Weight(row.Groups["weight"].Value))));
    }

    [Fact]
    public void Every_border_style_the_model_declares_has_exactly_one_rank()
    {
        // The table's completeness from the other side: FS-01 §6.6's enum and §9.1's table are two
        // lists of the same fourteen values, and a rank lookup over a value the table forgot would
        // silently answer 0 — "never draws" — for a style the file asked to draw.
        BorderStyle[] declared = Enum.GetValues<BorderStyle>();

        declared.Length.ShouldBe(14);
        BorderPrecedence.Table.Select(static row => row.Style).Order().ShouldBe(declared.Order());
        BorderPrecedence.Table.Select(static row => row.Rank).Order()
            .ShouldBe(Enumerable.Range(BorderPrecedence.NoneRank, BorderPrecedence.HighestRank + 1));

        foreach (BorderRankRow row in BorderPrecedence.Table)
        {
            BorderPrecedence.Rank(row.Style).ShouldBe(row.Rank);
            BorderPrecedence.WeightPx(row.Style).ShouldBe(row.WeightPx);
            BorderPrecedence.Draws(row.Style).ShouldBe(row.Style != BorderStyle.None);
        }
    }

    [Fact]
    public void Only_none_is_rank_zero_and_rank_zero_never_draws()
    {
        // §9.1: "rank 0 never draws". Asserted as an equivalence rather than as one direction: a
        // second style at rank 0 would stop drawing, and a non-zero rank on `none` would start.
        BorderPrecedence.Rank(BorderStyle.None).ShouldBe(BorderPrecedence.NoneRank);
        BorderPrecedence.Table.Where(static row => row.Rank == BorderPrecedence.NoneRank)
            .Select(static row => row.Style)
            .ShouldBe([BorderStyle.None]);

        Section("### 9.1 ", "### 9.2 ").ShouldContain("rank 0 never draws");

        BorderPrecedence.Winner(BorderEdge.None, BorderEdge.None).ShouldBeNull();
        BorderPrecedence.Winner(
            new BorderEdge(BorderStyle.None, Rgba.FromRgb(0xFF0000u)),
            new BorderEdge(BorderStyle.None, Rgba.FromRgb(0x00FF00u)))
            .ShouldBeNull("a colour on a style that never draws does not make it draw");
    }

    [Fact]
    public void The_higher_rank_wins_whichever_side_declares_it()
    {
        // Both orders of every unordered pair, so a comparison written the wrong way round cannot
        // pass by being tested from one side only.
        foreach (BorderRankRow high in BorderPrecedence.Table)
        {
            foreach (BorderRankRow low in BorderPrecedence.Table.Where(row => row.Rank < high.Rank))
            {
                var strong = new BorderEdge(high.Style, Rgba.FromRgb(0xAA0000u));
                var weak = new BorderEdge(low.Style, Rgba.FromRgb(0x0000AAu));

                BorderPrecedence.Winner(strong, weak).ShouldBe(new BorderPaint(high.Style, strong.Color!.Value));
                BorderPrecedence.Winner(weak, strong).ShouldBe(new BorderPaint(high.Style, strong.Color!.Value));
            }
        }
    }

    [Fact]
    public void A_tie_goes_to_the_near_side_which_is_the_upper_and_the_left_cell()
    {
        // §9.1: "Tie (equal rank, different color): for a horizontal edge the upper cell wins; for a
        // vertical edge the left cell wins". BorderPrecedence takes the near side first and
        // BorderLayer passes the upper cell for a horizontal edge and the left cell for a vertical
        // one — asserted there; here the primitive's own half.
        string section = Section("### 9.1 ", "### 9.2 ");
        section.ShouldContain("for a horizontal edge the **upper** cell wins");
        section.ShouldContain("for a vertical edge the **left** cell wins");

        foreach (BorderRankRow row in BorderPrecedence.Table.Where(static row => row.Style != BorderStyle.None))
        {
            var near = new BorderEdge(row.Style, Rgba.FromRgb(0xAA0000u));
            var far = new BorderEdge(row.Style, Rgba.FromRgb(0x0000AAu));

            BorderPrecedence.Winner(near, far).ShouldBe(new BorderPaint(row.Style, near.Color!.Value));
            BorderPrecedence.Winner(far, near).ShouldBe(new BorderPaint(row.Style, far.Color!.Value));
        }
    }

    [Fact]
    public void A_side_that_states_no_colour_draws_FS01s_black_default()
    {
        // FS-01 §6.7 rule 1: the border default is FF000000, "which is the consumer's to apply", and
        // this is the consumer. Applied before the comparison, so two equal-rank colourless sides are
        // the same stroke and §9.1's "different color" clause has nothing to distinguish.
        var stated = new BorderEdge(BorderStyle.Thin, null);

        BorderPrecedence.Winner(stated, BorderEdge.None).ShouldBe(new BorderPaint(BorderStyle.Thin, Rgba.Black));
        BorderPrecedence.Winner(BorderEdge.None, stated).ShouldBe(new BorderPaint(BorderStyle.Thin, Rgba.Black));
        BorderPrecedence.Winner(stated, new BorderEdge(BorderStyle.Thin, null))
            .ShouldBe(new BorderPaint(BorderStyle.Thin, Rgba.Black));
    }

    [Fact]
    public void A_style_outside_FS01s_fourteen_is_refused_rather_than_ranked()
    {
        // The enum is a closed set and a cast can still produce a value outside it. Answering 0 would
        // silently stop drawing a border; answering anything else would invent a rank.
        const BorderStyle outside = (BorderStyle)99;

        Should.Throw<ArgumentOutOfRangeException>(() => BorderPrecedence.Rank(outside));
        Should.Throw<ArgumentOutOfRangeException>(() => BorderPrecedence.WeightPx(outside));
        Should.Throw<ArgumentOutOfRangeException>(() => BorderStroke.WidthPt(outside));
        Should.Throw<ArgumentOutOfRangeException>(() => BorderStroke.Dash(outside));
    }

    [Fact]
    public void Winner_refuses_a_null_edge()
    {
        Should.Throw<ArgumentNullException>(() => BorderPrecedence.Winner(null!, BorderEdge.None));
        Should.Throw<ArgumentNullException>(() => BorderPrecedence.Winner(BorderEdge.None, null!));
    }

    /// <summary>The <c>ST_BorderStyle</c> token of a model value, as FS-01 §6.6 spells it.</summary>
    /// <remarks>
    /// Hand-written from §6.6's list rather than derived from the enum member's name: the two agree
    /// today by construction and the document is what the table's second column holds, so a rename
    /// of an enum member must not be able to satisfy this by itself.
    /// </remarks>
    private static string Token(BorderStyle style) => style switch
    {
        BorderStyle.None => "none",
        BorderStyle.Hair => "hair",
        BorderStyle.Thin => "thin",
        BorderStyle.Medium => "medium",
        BorderStyle.Thick => "thick",
        BorderStyle.Double => "double",
        BorderStyle.Dotted => "dotted",
        BorderStyle.Dashed => "dashed",
        BorderStyle.DashDot => "dashDot",
        BorderStyle.DashDotDot => "dashDotDot",
        BorderStyle.MediumDashed => "mediumDashed",
        BorderStyle.MediumDashDot => "mediumDashDot",
        BorderStyle.MediumDashDotDot => "mediumDashDotDot",
        BorderStyle.SlantDashDot => "slantDashDot",
        _ => throw new ArgumentOutOfRangeException(nameof(style), style, "Not an ST_BorderStyle value."),
    };

    /// <summary>The weight class of a §9.1 row: the leading pixel count, or 0 for <c>none</c>'s dash.</summary>
    private static int Weight(string cell)
    {
        Match px = Regex.Match(cell, @"(?<value>[0-9]+) px", RegexOptions.None);
        return px.Success ? int.Parse(px.Groups["value"].Value, CultureInfo.InvariantCulture) : 0;
    }

    private static string Section(string from, string to)
    {
        string document = RepoPaths.Text(Fs03);
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
