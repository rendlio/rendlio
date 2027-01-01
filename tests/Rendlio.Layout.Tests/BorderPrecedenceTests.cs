using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="BorderPrecedence"/> read back out of the FS-03 §9.1 table that states it.
/// </summary>
/// <remarks>
/// The table is parsed out of the document and not written down a second time here: a rank that moves in the
/// code and not in FS-03 fails, and so does the other way round. What Excel does is in the document, measured.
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
            .ShouldBe(Enumerable.Range(0, BorderPrecedence.HighestRank + 1));

        foreach (BorderRankRow row in BorderPrecedence.Table)
        {
            BorderPrecedence.Rank(row.Style).ShouldBe(row.Rank);
            BorderPrecedence.WeightPx(row.Style).ShouldBe(row.WeightPx);
        }
    }

    [Fact]
    public void Only_none_is_rank_zero_and_rank_zero_never_draws()
    {
        // §9.1: "rank 0 never draws". Asserted as an equivalence rather than as one direction: a
        // second style at rank 0 would stop drawing, and a non-zero rank on `none` would start.
        BorderPrecedence.Rank(BorderStyle.None).ShouldBe(0);
        BorderPrecedence.Table.Where(static row => row.Rank == 0)
            .Select(static row => row.Style)
            .ShouldBe([BorderStyle.None]);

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
                // The weaker one is the darker one, so the colours cannot decide it.
                var strong = new BorderEdge(high.Style, Rgba.FromRgb(0xAA0000u));
                var weak = new BorderEdge(low.Style, Rgba.FromRgb(0x000011u));

                BorderPrecedence.Winner(strong, weak).ShouldBe(BorderPaint.Of(strong));
                BorderPrecedence.Winner(weak, strong).ShouldBe(BorderPaint.Of(strong));
            }
        }
    }

    /// <summary>The nineteen pairs of sheet <c>Ties</c>, the winner first; an empty string is a side without a colour.</summary>
    [Theory]
    [InlineData("0000FF", "FF0000")]
    [InlineData("FF0000", "00FF00")]
    [InlineData("0000FF", "00FF00")]
    [InlineData("FF0000", "808080")]
    [InlineData("0000FF", "404040")]
    [InlineData("0000FF", "202020")]
    [InlineData("FF00FF", "00FF00")]
    [InlineData("FF0000", "00A000")]
    [InlineData("005500", "FF0000")]
    [InlineData("808080", "00FF00")]
    [InlineData("101010", "E0E0E0")]
    [InlineData("004000", "FF0000")]
    [InlineData("400000", "0000FF")]
    [InlineData("FF80FF", "FFFF00")]
    [InlineData("", "FF0000")]
    [InlineData("", "101010")]
    public void Of_two_equal_styles_the_colour_that_is_darker_to_the_eye_wins(string darker, string lighter)
    {
        static BorderEdge Thin(string rgb) => new(
            BorderStyle.Thin, rgb.Length == 0 ? null : Rgba.FromRgb(Convert.ToUInt32(rgb, 16)));

        BorderPrecedence.Winner(Thin(darker), Thin(lighter)).ShouldBe(BorderPaint.Of(Thin(darker)));
        BorderPrecedence.Winner(Thin(lighter), Thin(darker)).ShouldBe(BorderPaint.Of(Thin(darker)));
    }

    [Fact]
    public void A_hair_line_is_black_whatever_colour_it_states()
    {
        var hair = new BorderEdge(BorderStyle.Hair, Rgba.FromRgb(0xAAAAAAu));

        BorderPrecedence.Winner(hair, BorderEdge.None).ShouldBe(new BorderPaint(BorderStyle.Hair, Rgba.Black));
        BorderPaint.Of(hair).ShouldBe(new BorderPaint(BorderStyle.Hair, Rgba.Black));
    }

    /// <summary>
    /// A line in the system's background gives way to every other one, whatever the two styles are: also to another white
    /// one and to a hair line. Of two such lines the rank decides, and a hair line in that colour is a thin one.
    /// </summary>
    [Fact]
    public void A_line_in_the_systems_background_gives_way_to_every_other_one()
    {
        static BorderEdge Background(BorderStyle style) => new(style, Rgba.White) { IsBackground = true };

        BorderStyle[] drawn = [.. BorderPrecedence.Table.Select(static row => row.Style).Where(static style => style != BorderStyle.None)];
        foreach ((BorderStyle background, BorderStyle other) in drawn.SelectMany(_ => drawn, static (one, two) => (one, two)))
        {
            foreach (Rgba colour in (ReadOnlySpan<Rgba>)[Rgba.Black, Rgba.White])
            {
                var edge = new BorderEdge(other, colour);

                BorderPrecedence.Winner(Background(background), edge).ShouldBe(BorderPaint.Of(edge));
                BorderPrecedence.Winner(edge, Background(background)).ShouldBe(BorderPaint.Of(edge));
            }
        }

        BorderPrecedence.Winner(Background(BorderStyle.Thin), Background(BorderStyle.Thick))
            .ShouldBe(new BorderPaint(BorderStyle.Thick, Rgba.White, IsBackground: true));
        BorderPrecedence.Winner(Background(BorderStyle.Hair), BorderEdge.None)
            .ShouldBe(new BorderPaint(BorderStyle.Thin, Rgba.White, IsBackground: true));
    }

    [Fact]
    public void A_side_that_states_no_colour_draws_FS01s_black_default()
    {
        // FS-01 §6.7 rule 1: the border default is FF000000, "which is the consumer's to apply", and
        // this is the consumer.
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
