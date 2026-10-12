using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §18's worked examples — "each row becomes a fixture assertion verified against real Excel"
/// — read out of the FS document and matched against the fixture cases that claim them.
/// </summary>
/// <remarks>
/// <para>A NUM fixture case may carry a <c>row</c>, and that number is a claim about the FS: it says
/// this case reproduces §18 row N. Nothing checked the claim. Everything else in the corpus is
/// double-entered against the thing it describes — the workbook bytes against the generator, the
/// JSON's palette against the styles part, §14's colour table and §16's built-in codes against the
/// document — and this is the missing entry for the one table the FS itself calls normative row by
/// row. A case that quietly asserted a different value, a different code or a different string from
/// the row it names would be green everywhere else, because
/// <see cref="ExpectedStringsFixtureTests"/> compares the case against the engine and the engine is
/// what the row exists to judge.</para>
/// <para>Both directions of the row are checked, and against the engine as well as against the
/// JSON: the case's value and format code are §18's, and §18's Expected-output column is translated
/// into the segment vocabulary and compared to the case's <c>segments</c> <em>and</em> to what
/// <see cref="INumberFormatEngine.Format"/> produces — so a failure here does not depend on the
/// driver having run, and the FS is the oracle for both.</para>
/// <para><b>The translation is §18's own legend and nothing more.</b> A backticked span is literal
/// output, a middle dot inside one is a required space, the skip marker is an
/// <see cref="OutSkip"/>, and prose outside the backticks is commentary — except the two outputs
/// §18 spells in words rather than in the legend, "hash fill" and "(empty string)". A W-code the
/// prose names has to be produced and an <c>#RRGGBB</c> it names has to be the colour override. A
/// row whose Expected-output column this reader cannot translate fails saying so, rather than
/// silently asserting less than the row states.</para>
/// </remarks>
public sealed class Fs02WorkedExamplesTests
{
    private const string Fs02 = "docs/FS/FS-02-number-formats.md";
    private const string Area = "NUM";

    /// <summary>How many numbered rows §18 prints.</summary>
    private const int RowCount = 50;

    /// <summary>§18's legend: this marks a required space inside a literal.</summary>
    private const char RequiredSpace = '·';

    /// <summary>
    /// §18's legend: this marker followed by <c>(c)</c> is an <see cref="OutSkip"/> of c.
    /// </summary>
    private const char SkipMarker = '⌴';

    /// <summary>
    /// One row of §18's table: <c>| # | Value | Format code | Expected output |</c>. No cell holds
    /// an escaped pipe, and <see cref="The_table_this_reader_walks_is_S18s_own"/> is what says so: a
    /// cell that grew one would drop a row from the count rather than mis-parse quietly.
    /// </summary>
    private static readonly Regex ExampleRow = new(
        @"^\|\s*(?<number>[0-9]{1,2})\s*\|(?<value>[^|]*)\|(?<code>[^|]*)\|(?<expected>[^|]*)\|",
        RegexOptions.Multiline,
        TimeSpan.FromSeconds(5));

    /// <summary>A backticked span of a table cell.</summary>
    private static readonly Regex Quoted = new(
        @"`(?<span>[^`]*)`",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    /// <summary>A W-code §18 names in prose, e.g. row 39's <c>W2105</c>.</summary>
    private static readonly Regex WarningCode = new(
        @"W2[0-9]{3}",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    /// <summary>An sRGB triple §18 names in prose, e.g. row 10's <c>#FF0000</c>.</summary>
    private static readonly Regex Srgb = new(
        @"#(?<rgb>[0-9A-Fa-f]{6})\b",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    /// <summary>A value class §18 names in prose, e.g. row 41's <c>class Text</c>.</summary>
    private static readonly Regex ClassName = new(
        @"class (?<name>[A-Z][a-z]+)",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    /// <summary>Every NUM fixture case that claims a §18 row, as (fixture id, case index, row).</summary>
    public static TheoryData<string, int, int> RowClaims
    {
        get
        {
            var data = new TheoryData<string, int, int>();
            foreach (string fixture in RepoPaths.FixturesIn(Area))
            {
                if (!File.Exists(Path.Combine(RepoPaths.Fixture(fixture), ExpectedStrings.FileName)))
                {
                    continue;
                }

                ExpectedStringsFile file = ExpectedStrings.Load(fixture);
                for (int index = 0; index < file.Cases.Length; index++)
                {
                    if (file.Cases[index].Row is int row)
                    {
                        data.Add(fixture, index, row);
                    }
                }
            }

            return data;
        }
    }

    /// <summary>
    /// The reader's own non-vacuity guard. A regex that stopped matching §18's rows — a renumbered
    /// table, a fourth column, an escaped pipe in a cell — would make the theory below run over
    /// nothing found and pass.
    /// </summary>
    [Fact]
    public void The_table_this_reader_walks_is_S18s_own()
    {
        MatchCollection rows = ExampleRow.Matches(Table());

        rows.Count.ShouldBe(
            RowCount,
            customMessage: "§18 prints one numbered row per worked example. A row added there is a "
                + "new normative assertion and this count moves with it; a row this reader stopped "
                + "matching is an assertion nothing makes.");
        rows.Select(static row => int.Parse(row.Groups["number"].Value, CultureInfo.InvariantCulture))
            .ShouldBe(Enumerable.Range(1, RowCount));

        foreach (Match row in rows)
        {
            // Every Format-code cell is exactly one backticked span, which is what lets a case's
            // formatCode be compared to it character for character.
            Quoted.Count(row.Groups["code"].Value).ShouldBe(1, row.Value);
        }
    }

    /// <param name="fixture">The fixture id.</param>
    /// <param name="index">The case index.</param>
    /// <param name="row">The §18 row the case claims.</param>
    [Theory]
    [MemberData(nameof(RowClaims))]
    public void Every_case_that_claims_a_S18_row_reproduces_it(string fixture, int index, int row)
    {
        Match example = Row(row);
        ExpectedStringsFile file = ExpectedStrings.Load(fixture);
        ExpectedStringsCase item = file.Cases[index];
        string where = FormattableString.Invariant(
            $"{fixture} case {index} claims FS-02 §18 row {row}: {example.Value.Trim()}");

        Quote(example.Groups["code"].Value, where).ShouldBe(item.FormatCode, where);
        AssertValue(example.Groups["value"].Value, item, where);

        string expected = Rendering(example.Groups["expected"].Value, where);
        ExpectedStringsSegment[] stated = item.Expect.Segments.ShouldNotBeNull(
            $"{where}: a §18 row states an output, so a case claiming one is render tier and has to "
            + "carry `segments`.");
        ExpectedStrings.Describe(stated).ShouldBe(expected, where);

        // And through the engine, so the row is asserted here whether or not the driver ran.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            item.FormatCode,
            ExpectedStrings.Culture(item.Culture ?? file.EngineCulture),
            item.Date1904 ?? file.Date1904,
            Palette(file));
        FormatResult result = engine.Format(ExpectedStrings.Cell(item.Value), compiled);
        ExpectedStrings.Describe(result.Segments).ShouldBe(expected, where);

        AssertProse(example.Groups["expected"].Value, compiled, result, item, where);
    }

    /// <summary>
    /// §18's Value column against the case's value. The column is the cell's raw value, so it is
    /// compared as one — a double, the literal a text row prints, or §13's invariant spelling of a
    /// boolean or an error kind.
    /// </summary>
    private static void AssertValue(string cell, ExpectedStringsCase item, string where)
    {
        switch (item.Value.Kind)
        {
            case "number":
                item.Value.Number.ShouldBe(
                    double.Parse(cell.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture),
                    where);
                break;

            case "text":
                item.Value.Text.ShouldBe(Quote(cell, where), where);
                break;

            case "boolean":
                {
                    // §13: TRUE and FALSE are invariant literals, so §18's column is the cell's value
                    // spelled the one way §13 admits. Compared in that direction — value to column —
                    // like the error row below, so a column this reader cannot spell fails loudly.
                    CellValue boolean = ExpectedStrings.Cell(item.Value);
                    (boolean.Boolean ? "TRUE" : "FALSE").ShouldBe(cell.Trim(), where);
                    break;
                }

            case "error":
                {
                    // §13: the column is the canonical literal FS-01 §4.3 pins for the kind — and for
                    // Unknown, the source text FS-01 preserved, which is what §13 renders in its place.
                    CellValue error = ExpectedStrings.Cell(item.Value);
                    string literal = error.Error == ExcelError.Unknown
                        ? error.Text ?? string.Empty
                        : ErrorLiterals.Of(error.Error);
                    literal.ShouldBe(cell.Trim(), where);
                    break;
                }

            default:
                throw new InvalidOperationException(
                    $"{where}: this reader translates §18's Value column for number, text, boolean "
                    + $"and error cases. A '{item.Value.Kind}' row needs the column read the way "
                    + "§13 spells it, not this method's silence.");
        }
    }

    /// <summary>
    /// The three things §18 states in prose beside the literal: a W-code the case must produce, an
    /// <c>#RRGGBB</c> the colour override must be, and a value class.
    /// </summary>
    private static void AssertProse(
        string cell,
        CompiledFormat compiled,
        FormatResult result,
        ExpectedStringsCase item,
        string where)
    {
        string prose = Prose(cell);
        string[] produced =
        [
            .. compiled.Diagnostics.Concat(result.Diagnostics).Select(static entry => entry.Code),
        ];

        foreach (Match code in WarningCode.Matches(prose))
        {
            produced.ShouldContain(code.Value, where);
        }

        if (Srgb.Match(prose) is { Success: true } colour)
        {
            // FS-00 §6: a colour crosses this module's boundary as 0xRRGGBBAA, and §18 prints the
            // opaque triple — the same conversion §14's own table reader makes.
            uint rgba = 0xFFu | (uint.Parse(
                colour.Groups["rgb"].Value,
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture) << 8);
            result.ColorOverride.ShouldBe(rgba, where);
            ExpectedStrings.Color(item.Expect.ColorOverride.ShouldNotBeNull(
                    $"{where}: §18 names a colour for this row, so the case has to state one."))
                .ShouldBe(rgba, where);
        }

        if (ClassName.Match(prose) is { Success: true } valueClass)
        {
            result.Class.ShouldBe(
                Enum.Parse<ValueClass>(valueClass.Groups["name"].Value, ignoreCase: false),
                where);
        }
    }

    /// <summary>
    /// §18's Expected-output column as a segment list, described the way the fixture format spells
    /// one so the two are comparable.
    /// </summary>
    private static string Rendering(string cell, string where)
    {
        string prose = Prose(cell);
        var segments = new List<OutSegment>();

        // §6 step 1.4 and §10.5 both output a fill whose count layout resolves (OPEN-3), which is
        // why §18 writes those rows in words instead of in the legend. Row 36 also backticks a hash
        // as illustration, so the words are read first.
        if (prose.Contains("hash fill", StringComparison.Ordinal))
        {
            segments.Add(new OutFill('#'));
            return ExpectedStrings.Describe(segments);
        }

        string literal = string.Concat(
            Quoted.Matches(cell).Select(static span => span.Groups["span"].Value));
        if (literal.Length == 0)
        {
            prose.ShouldContain(
                "(empty string)",
                customMessage: $"{where}: the Expected-output column backticks no literal, so the "
                    + "row has to be one of the outputs §18 states in words.");
            return ExpectedStrings.Describe(segments);
        }

        var run = new StringBuilder();
        for (int index = 0; index < literal.Length; index++)
        {
            if (literal[index] != SkipMarker)
            {
                run.Append(literal[index] == RequiredSpace ? ' ' : literal[index]);
                continue;
            }

            // The legend's skip marker: four characters, and the one in the middle is the skip's.
            (index + 3 < literal.Length).ShouldBeTrue(where);
            literal[index + 1].ShouldBe('(', where);
            literal[index + 3].ShouldBe(')', where);
            Flush(segments, run);
            segments.Add(new OutSkip(literal[index + 2]));
            index += 3;
        }

        Flush(segments, run);
        return ExpectedStrings.Describe(segments);
    }

    private static void Flush(List<OutSegment> segments, StringBuilder run)
    {
        if (run.Length > 0)
        {
            segments.Add(new OutText(run.ToString()));
            run.Clear();
        }
    }

    private static string Prose(string cell) => Quoted.Replace(cell, string.Empty);

    private static string Quote(string cell, string where)
    {
        MatchCollection spans = Quoted.Matches(cell);
        spans.Count.ShouldBe(1, $"{where}: '{cell.Trim()}' is not one backticked literal.");
        return spans[0].Groups["span"].Value;
    }

    private static Match Row(int number)
    {
        Match[] rows =
        [
            .. ExampleRow.Matches(Table()).Where(row => string.Equals(
                row.Groups["number"].Value,
                number.ToString(CultureInfo.InvariantCulture),
                StringComparison.Ordinal)),
        ];

        rows.Length.ShouldBe(
            1,
            customMessage: FormattableString.Invariant(
                $"FS-02 §18 has to print exactly one row {number} for a fixture case to claim it."));
        return rows[0];
    }

    /// <summary>§18's table, sliced off the document so no other table's rows can match.</summary>
    private static string Table()
    {
        string document = RepoPaths.Text(Fs02);
        int start = document.IndexOf("## 18. ", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, Fs02);
        int end = document.IndexOf("## Feature registry entries", start, StringComparison.Ordinal);
        end.ShouldBeGreaterThan(start, Fs02);
        return document[start..end];
    }

    private static IReadOnlyList<uint> Palette(ExpectedStringsFile file) =>
        file.Palette is null
            ? IndexedPalette.Default.LegacyValues
            : [.. file.Palette.Select(ExpectedStrings.Color)];
}
