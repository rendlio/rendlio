using System.IO.Compression;
using System.Xml.Linq;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/linebreak-uax14</c> — the seven cells FS-06 §12's Fixtures row names, cut
/// into the break units FS-03 §8.5's greedy fill will be handed.
/// </summary>
/// <remarks>
/// <para>
/// The oracle for the algorithm as a whole is Unicode's own file, asserted by
/// <see cref="LineBreakConformanceTests"/> over all ten thousand of its cases. This suite is the
/// other half and answers a question that file cannot: whether the units a <em>spreadsheet's</em>
/// text comes out in are the ones a reader would want. Every row below is written out as the units
/// themselves rather than as a count, so a rule that fused two units or split one names itself.
/// </para>
/// <para>
/// <b>The workbook is the input, and it is read rather than assumed.</b>
/// <see cref="The_workbooks_cells_are_the_strings_the_assertions_break"/> pulls the seven inline
/// strings back out of the committed <c>input.xlsx</c> and holds them to
/// <see cref="TextFixtures.LineBreakCells"/>. Without it the workbook would be a file beside the
/// fixture rather than its input, and the no-break space — the one cell whose whole point is a
/// character that looks like another one — could be lost in the round trip with every assertion
/// still green.
/// </para>
/// <para>
/// <b>What is not asserted here is where the lines fall.</b> That is FS-03 §8.5's, and FS-03 is not
/// this front's to implement: a unit's width needs the column, the indent and a shaped advance.
/// The fixture's <c>README.md</c> records the ordering between the two.
/// </para>
/// </remarks>
public sealed class LineBreakFixtureTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// The seven cells, and the units each is cut into — the fixture's assertion, in full.
    /// </summary>
    /// <remarks>
    /// The rule that decides each is named in the fixture's <c>README.md</c> table, row for row.
    /// </remarks>
    public static TheoryData<string, string[]> Cells
    {
        get
        {
            TheoryData<string, string[]> data = [];
            foreach ((string text, string[] units) in Rows)
            {
                data.Add(text, units);
            }

            return data;
        }
    }

    private static (string Text, string[] Units)[] Rows =>
    [
        // LB18 breaks after each space, and the space stays with the unit it follows.
        ("Rendlio Sheets renders", ["Rendlio ", "Sheets ", "renders"]),

        // The Example 7 number pattern, whole: the annex's default LB25 would allow a break here.
        ("$1,234.56", ["$1,234.56"]),

        // LB21 holds the break before each hyphen and Example 7's (OP | HY) × NU holds it after.
        ("2026-09-05", ["2026-09-05"]),

        // LB30's own example: the parenthesis may not start a line after a letter.
        ("person(s) welcome", ["person(s) ", "welcome"]),

        // The hyphen that does break — LB21 prohibits before it, nothing prohibits after.
        ("state-of-the-art", ["state-", "of-", "the-", "art"]),

        // U+00A0 is GL, not SP: LB12/LB12a make the whole thing one unit.
        ("no\u00A0break", ["no\u00A0break"]),

        // ID falls through to LB31, so every pair of ideographs is a break opportunity.
        ("中文", ["中", "文"]),
    ];

    [Theory]
    [MemberData(nameof(Cells))]
    public void The_fixtures_cells_break_into_their_units(string text, string[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);

        Units(text).ShouldBe(expected);
    }

    /// <summary>
    /// The committed workbook's cells are the strings the theory above breaks.
    /// </summary>
    [Fact]
    public void The_workbooks_cells_are_the_strings_the_assertions_break()
    {
        CellText().ShouldBe(TextFixtures.LineBreakCells);

        // And the theory covers every one of them, in the workbook's own row order.
        Rows.Select(static row => row.Text).ShouldBe(TextFixtures.LineBreakCells);
    }

    /// <summary>
    /// No cell of the fixture reports a hard break, and one written with an LF does.
    /// </summary>
    /// <remarks>
    /// The seven cells are all soft-break cases on purpose — FS-03 §8.5 step 1 has already split on
    /// U+000A by the time it asks this front anything, so a hard break inside a fixture cell would
    /// be a shape the consumer never passes. The claim that they carry none is worth an assertion
    /// anyway, because it is what makes <see cref="LineBreakUnit.Mandatory"/> a signal in the seven
    /// rows above rather than a column of <c>false</c> nobody looked at; the LF beside it is the
    /// control that proves the flag can be <c>true</c> at all.
    /// </remarks>
    [Fact]
    public void The_fixtures_cells_carry_no_hard_break_and_an_LF_does()
    {
        foreach (string text in TextFixtures.LineBreakCells)
        {
            LineBreaker.Segment(text).ShouldAllBe(static unit => !unit.Mandatory, text);
        }

        IReadOnlyList<LineBreakUnit> across = LineBreaker.Segment("first\nsecond");

        across.Count.ShouldBe(2);
        across[0].Mandatory.ShouldBeTrue();
        across[1].Mandatory.ShouldBeFalse();
    }

    private static IReadOnlyList<string> Units(string text) =>
        [.. LineBreaker.Segment(text).Select(unit => text.Substring(unit.Start, unit.Length))];

    private static IReadOnlyList<string> CellText()
    {
        using FileStream file = File.OpenRead(
            TextRepoPaths.FixtureFile(TextFixtures.LineBreakUax14, "input.xlsx"));
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        using Stream sheet = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();

        return
        [
            .. XDocument.Load(sheet)
                .Descendants(Main + "c")
                .Select(static cell => cell.Element(Main + "is")?.Element(Main + "t")?.Value)
                .Where(static value => value is not null)
                .Select(static value => value!),
        ];
    }
}
