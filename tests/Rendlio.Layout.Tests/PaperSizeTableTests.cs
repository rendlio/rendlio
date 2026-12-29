using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §5.1's paper-size table, read out of the document and compared against
/// <see cref="PaperSizes"/> — every code, both dimensions, and the conversion constant that
/// produces them.
/// </summary>
/// <remarks>
/// <para>
/// §5.1 publishes two things per row and they are not the same number: a size in the unit the
/// format's own table uses, and a points column "rounded to 2 dp for display". The section then says
/// which one is normative — "the implementation computes from the exact constant" — so the tests
/// below assert the code against the <em>first</em> column and only cross-check the second to two
/// decimals. A transcription of the display column would put A4 0.0044 pt narrow on every page, and
/// no golden would catch it, because the golden would be written from the same transcription.
/// </para>
/// <para>
/// The table is parsed rather than copied for the reason <c>LayoutConstantsTests</c> parses its
/// constants: a row added to or corrected in FS-03 has to move the code, and a code change has to
/// move FS-03.
/// </para>
/// </remarks>
public sealed class PaperSizeTableTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    /// <summary>
    /// One row of §5.1's table: <c>| code | name | w × h unit | pw × ph |</c>. The name group is
    /// <c>[^|]+</c> because two rows carry digits and punctuation in the name (<c>10×14</c>,
    /// <c>Envelope #10</c>) and one carries a parenthesis (<c>B4 (JIS)</c>).
    /// </summary>
    private static readonly Regex TableRow = new(
        @"^\|\s*(?<code>[0-9]+)\s*\|(?<name>[^|]+)\|\s*(?<width>[0-9.]+) × (?<height>[0-9.]+) (?<unit>in|mm)\s*\|"
            + @"\s*(?<displayWidth>[0-9.]+) × (?<displayHeight>[0-9.]+)\s*\|",
        RegexOptions.Multiline);

    [Fact]
    public void The_module_tabulates_exactly_the_codes_section_5_1_prints()
    {
        // Read before anything is compared against it: a table parser that matched nothing would
        // make every assertion below pass over an empty set, which is the one failure a
        // document-as-oracle test cannot afford.
        List<Match> rows = Rows();

        rows.Count.ShouldBe(34);
        PaperSizes.Count.ShouldBe(rows.Count);

        PaperSizes.Codes().ShouldBe(
            rows.Select(static row => int.Parse(row.Groups["code"].Value, CultureInfo.InvariantCulture)).Order());
    }

    [Fact]
    public void Every_row_resolves_to_the_size_stated_in_its_own_unit()
    {
        // The normative column. Inches × 72 and millimetres × (72 / 25.4), both exact, and both
        // compared to the full double the module holds rather than to a rounded display value.
        foreach (Match row in Rows())
        {
            int code = int.Parse(row.Groups["code"].Value, CultureInfo.InvariantCulture);
            double width = Number(row, "width");
            double height = Number(row, "height");
            double perUnit = string.Equals(row.Groups["unit"].Value, "in", StringComparison.Ordinal)
                ? PaperSizes.PointsPerInch
                : PaperSizes.PointsPerInch / PaperSizes.MillimetresPerInch;

            PaperSizes.TryGet(code, out PaperSize size).ShouldBeTrue(row.Value);

            // Exact, with no tolerance: both sides apply the same two operations in the same order,
            // so a difference of one representation step is a difference in the arithmetic itself.
            size.WidthPt.ShouldBe(width * perUnit, customMessage: row.Value);
            size.HeightPt.ShouldBe(height * perUnit, customMessage: row.Value);
        }
    }

    [Fact]
    public void Every_row_agrees_with_its_display_column_to_two_decimals()
    {
        // The other direction, and the one that catches a typo in the unit column: a row whose
        // stated millimetres were mistyped would still satisfy the test above (it computes from the
        // same typo) and would disagree with the points FS-03 prints beside it.
        foreach (Match row in Rows())
        {
            int code = int.Parse(row.Groups["code"].Value, CultureInfo.InvariantCulture);
            PaperSizes.TryGet(code, out PaperSize size).ShouldBeTrue(row.Value);

            Math.Round(size.WidthPt, 2)
                .ShouldBe(Number(row, "displayWidth"), tolerance: 1e-9, customMessage: row.Value);
            Math.Round(size.HeightPt, 2)
                .ShouldBe(Number(row, "displayHeight"), tolerance: 1e-9, customMessage: row.Value);
        }
    }

    [Fact]
    public void The_millimetre_rows_are_computed_and_not_transcribed_from_the_display_column()
    {
        // §5.1's own instruction, as an assertion. A4's width is 595.2755905511811 pt and the table
        // prints 595.28 — a difference of 0.0044 pt, which is under FS-03's EPS at one edge and is
        // not under it once a hundred column widths have accumulated against a page budget. So the
        // two must NOT be equal: equality here would mean the display column had been typed in.
        PaperSizes.TryGet(9, out PaperSize a4).ShouldBeTrue();

        a4.WidthPt.ShouldNotBe(595.28);
        a4.HeightPt.ShouldNotBe(841.89);
        a4.WidthPt.ShouldBe(210.0 * (PaperSizes.PointsPerInch / PaperSizes.MillimetresPerInch));

        // And the constant is the division FS-03 states, not a pre-divided decimal.
        RepoPaths.Text(Fs03).ShouldContain("mm → pt conversion constant: `72 / 25.4` exactly");
    }

    [Fact]
    public void The_inch_rows_are_exact_because_seventy_two_is_exact()
    {
        // No tolerance anywhere on this path: 8.5 and 11 are both representable and 72 is a power of
        // two times nine, so Letter is 612 × 792 to the bit. A tolerance here would hide a unit slip.
        PaperSizes.TryGet(1, out PaperSize letter).ShouldBeTrue();

        letter.WidthPt.ShouldBe(612.0);
        letter.HeightPt.ShouldBe(792.0);
        PaperSizes.Letter.ShouldBe(letter);
        PaperSizes.LetterCode.ShouldBe(1);
    }

    [Theory]
    [InlineData(DefaultPaper.Letter, "letter", 8.5 * 72.0, 11.0 * 72.0)]
    [InlineData(DefaultPaper.Legal, "legal", 8.5 * 72.0, 14.0 * 72.0)]
    [InlineData(DefaultPaper.A3, "a3", 297.0 * 72.0 / 25.4, 420.0 * 72.0 / 25.4)]
    [InlineData(DefaultPaper.A4, "a4", 210.0 * 72.0 / 25.4, 297.0 * 72.0 / 25.4)]
    [InlineData(DefaultPaper.A5, "a5", 148.0 * 72.0 / 25.4, 210.0 * 72.0 / 25.4)]
    public void A_default_paper_is_the_size_its_name_says(DefaultPaper paper, string token, double width, double height)
    {
        paper.ToToken().ShouldBe(token);
        PaperSizes.Of(paper).WidthPt.ShouldBe(width, tolerance: 1e-9);
        PaperSizes.Of(paper).HeightPt.ShouldBe(height, tolerance: 1e-9);
    }

    [Fact]
    public void Every_default_paper_has_a_token_and_a_size_and_nothing_else_has()
    {
        DefaultPaper[] papers = Enum.GetValues<DefaultPaper>();
        papers.Select(static paper => paper.ToToken()).Distinct(StringComparer.Ordinal).Count().ShouldBe(papers.Length);
        papers.Select(PaperSizes.Of).Distinct().Count().ShouldBe(papers.Length);
        default(DefaultPaper).ShouldBe(DefaultPaper.Letter);

        Should.Throw<ArgumentOutOfRangeException>(() => ((DefaultPaper)97).ToToken());
        Should.Throw<ArgumentOutOfRangeException>(() => PaperSizes.Of((DefaultPaper)97));
    }

    [Fact]
    public void Ledger_keeps_the_orientation_its_row_states_rather_than_being_normalised()
    {
        // Code 4 is the one row of §5.1's "portrait" column whose width exceeds its height (17 × 11
        // in). Normalising the pair — sorting it, or assuming portrait means tall — would silently
        // turn Ledger into Tabloid, which is code 3 and a different page.
        PaperSizes.TryGet(4, out PaperSize ledger).ShouldBeTrue();
        PaperSizes.TryGet(3, out PaperSize tabloid).ShouldBeTrue();

        ledger.WidthPt.ShouldBe(1224.0);
        ledger.HeightPt.ShouldBe(792.0);
        ledger.ShouldNotBe(tabloid);
        ledger.Swapped().ShouldBe(tabloid);
    }

    [Theory]
    [InlineData("210mm", 210.0 * 72.0 / 25.4)]
    [InlineData("21cm", 210.0 * 72.0 / 25.4)]
    [InlineData("8.5in", 612.0)]
    [InlineData("612pt", 612.0)]
    [InlineData("51pc", 612.0)]
    [InlineData("51pi", 612.0)]
    public void Every_unit_section_5_1_names_reads_as_points(string measure, double expected)
    {
        // "units mm|cm|in|pt|pc|pi". §5.1 gives a constant for the first only; the rest follow from
        // the point being 1/72 in and the pica 12 pt, which are ECMA-376's own unit definitions and
        // not a behaviour to discover.
        UniversalMeasure.TryReadPoints(measure, out double points).ShouldBeTrue(measure);
        points.ShouldBe(expected, tolerance: 1e-9);

        RepoPaths.Text(Fs03).ShouldContain("units mm|cm|in|pt|pc|pi");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("210")]
    [InlineData("210xx")]
    [InlineData("mm")]
    [InlineData("-5mm")]
    [InlineData("+5mm")]
    [InlineData("1e2mm")]
    [InlineData(" 210mm")]
    [InlineData("210mm ")]
    [InlineData("210 mm")]
    [InlineData(".5mm")]
    [InlineData("5.mm")]
    [InlineData("2,10mm")]
    [InlineData("0mm")]
    [InlineData("0.0in")]
    public void A_measure_outside_the_types_lexical_space_is_refused(string? measure)
    {
        // ST_PositiveUniversalMeasure is `[0-9]+(\.[0-9]+)?(mm|cm|in|pt|pc|pi)`, so none of these is
        // one — and a zero magnitude, which the pattern does admit, is not a page. Refusing here is
        // what makes OPEN-16's fallback reachable: §5.1's code column governs instead.
        UniversalMeasure.TryReadPoints(measure, out double points).ShouldBeFalse(measure ?? "<null>");
        points.ShouldBe(0.0);
    }

    /// <summary>§5.1's table rows, parsed out of the section rather than out of the whole document.</summary>
    /// <returns>The matches, in document order.</returns>
    private static List<Match> Rows()
    {
        string document = RepoPaths.Text(Fs03);
        int start = document.IndexOf("### 5.1 Paper size", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "§5.1's heading is gone from " + Fs03);
        int end = document.IndexOf("### 5.2 ", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, "§5.2's heading is gone from " + Fs03);

        return TableRow.Matches(document[start..end]).ToList();
    }

    private static double Number(Match row, string group) =>
        double.Parse(row.Groups[group].Value, CultureInfo.InvariantCulture);
}
