using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The six <c>spec/fixtures/REC/format-eval-certify-*</c> certification workbooks and the 1904
/// variant, read for the half of their contract that needs <b>no formula engine</b>.
/// </summary>
/// <remarks>
/// <para><b>Why this exists in <c>rendlio.sln</c> at all.</b> What these fixtures are FOR is the
/// FS-11 §6 rule 1 measurement — does the engine reproduce the value Excel saved — and that needs
/// the Rust shim, so it lives in the native lane
/// (<c>native/tests/Rendlio.Recalc.Native.Tests/FormattingProfileCertificationTests.cs</c>) and
/// <c>dotnet test rendlio.sln</c> never runs it. The measurement rests on a SHAPE, though, and the
/// shape is checkable on any box: every row states its expression twice, the second statement
/// agrees with the first, the oracle cell actually carries a saved value, and the verdict column
/// says one of two things. A fixture that lost any of those would make the lane's measurement
/// silently narrower — a row whose <c>formulaText</c> went missing is simply not walked — and
/// nothing outside the lane would notice.</para>
/// <para><b>It is deliberately not a second certification.</b> Nothing here evaluates anything or
/// compares an engine with Excel. It asserts that the bytes are still the shape the measurement
/// reads.</para>
/// <para>The cross-check on the two statements is the same one
/// <c>tools/oracle-probe/fs11-format-eval-certify.ps1 -Verb verify</c> performs, and it is here as
/// well as there because the driver is not run by any gate.</para>
/// </remarks>
public sealed class FormatEvalCertifyFixtureTests
{
    /// <summary>The nine columns the driver writes, in order, as row 1 states them.</summary>
    private static readonly string[] Header =
        ["in1", "in2", "in3", "in4", "excel", "formulaText", "functions", "verdict", "note"];

    private const int ExcelColumn = 5;

    /// <summary>Column E's letter — the oracle column, as an address prefix.</summary>
    private const string OracleCell = "E";

    private const int TextColumn = 6;

    private const int FunctionsColumn = 7;

    private const int VerdictColumn = 8;

    private const int NoteColumn = 9;

    /// <summary>
    /// The clock rows' helper states this literally where the expression states <c>TODAY()</c> or
    /// <c>NOW()</c>, so the saved value is independent of the day the fixture was authored.
    /// </summary>
    private const string ReferenceLiteral = "DATE(2026,9,11)";

    /// <summary>The six family workbooks and the 1904 date variant, with their row counts.</summary>
    public static TheoryData<string, string, int> Fixtures =>
        new()
        {
            { "REC/format-eval-certify-logical", "input.xlsx", 28 },
            { "REC/format-eval-certify-math", "input.xlsx", 33 },
            { "REC/format-eval-certify-date", "input.xlsx", 26 },
            { "REC/format-eval-certify-date", "input-1904.xlsx", 12 },
            { "REC/format-eval-certify-text", "input.xlsx", 29 },
            { "REC/format-eval-certify-lookup", "input.xlsx", 20 },
            { "REC/format-eval-certify-operators", "input.xlsx", 33 },
        };

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_row_states_its_expression_twice_and_the_two_agree(
        string fixture, string file, int rows)
    {
        Dictionary<CellRef, CellValue> cells = Cells(fixture, file);

        for (int column = 1; column <= Header.Length; column++)
        {
            Text(cells, 1, column).ShouldBe(
                Header[column - 1],
                $"row 1 column {column} of {fixture}/{file} is the header the certification suite "
                + "reads its columns from");
        }

        List<string> wrong = [];
        int walked = 0;
        for (int row = 2; Text(cells, row, TextColumn).Length > 0; row++)
        {
            walked++;
            string text = Text(cells, row, TextColumn);

            // Column E is where Excel computed it, and its cached value IS the oracle. A cell with
            // a formula and no cached result would make the row unmeasurable rather than failing.
            cells.TryGetValue(new CellRef(row, ExcelColumn), out CellValue? excel).ShouldBeTrue(
                $"{fixture}/{file} row {row} states `{text}` and column E carries no value at all");

            if (excel is CellValue.Blank)
            {
                wrong.Add($"row {row}: column E is Blank, so Excel saved no result for `{text}`");
            }

            string verdict = Text(cells, row, VerdictColumn);
            if (verdict is not ("certified" or "not-certified"))
            {
                wrong.Add($"row {row}: verdict '{verdict}' is neither certified nor not-certified");
            }

            if (Text(cells, row, NoteColumn).Length == 0)
            {
                wrong.Add($"row {row}: states no note");
            }

            // The `functions` column may legitimately be empty — an operator row certifies no name,
            // and so does a row whose identifier spelling is FS-11 OPEN-21's — so it is read but
            // not required. What IS required is that it never names something with a space in it,
            // which would make the suite's comma split silently wrong.
            foreach (string function in Text(cells, row, FunctionsColumn)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (function.Contains(' ', StringComparison.Ordinal))
                {
                    wrong.Add($"row {row}: '{function}' is not a function identifier");
                }
            }
        }

        walked.ShouldBe(
            rows,
            $"{fixture}/{file} has {walked.ToString(CultureInfo.InvariantCulture)} certification "
            + "rows and this theory row states a different number. A fixture that lost rows would "
            + "narrow the native lane's measurement without failing it.");

        string.Join("; ", wrong).ShouldBeEmpty(fixture + "/" + file + " is not the shape the "
            + "certification suite reads");
    }

    /// <summary>
    /// The cross-check that makes the fixture's two statements one statement: column E's formula is
    /// column F's text with a leading <c>=</c>.
    /// </summary>
    /// <remarks>
    /// The clock rows are the one place the two deliberately differ, and they are checked rather
    /// than exempted: the helper states <c>DATE(2026,9,11)</c> exactly where the expression states
    /// <c>TODAY()</c> or <c>NOW()</c>, so substituting it back has to reproduce the formula
    /// character for character. A row where that substitution did not close the gap would be a row
    /// whose oracle answers a different question from the one the engine is asked.
    /// </remarks>
    /// <param name="fixture">The fixture directory.</param>
    /// <param name="file">The workbook.</param>
    /// <param name="rows">The certification row count, unused here.</param>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_oracle_cell_holds_the_formula_the_text_column_states(
        string fixture, string file, int rows)
    {
        _ = rows;

        Dictionary<string, string> formulas = Formulas(fixture, file);
        Dictionary<CellRef, CellValue> cells = Cells(fixture, file);

        List<string> wrong = [];
        int compared = 0;
        for (int row = 2; Text(cells, row, TextColumn).Length > 0; row++)
        {
            string text = Text(cells, row, TextColumn);
            formulas.TryGetValue(OracleCell + row.ToString(CultureInfo.InvariantCulture), out string? formula).ShouldBeTrue(
                $"{fixture}/{file} row {row}: column E is not a formula cell, so nothing in it is "
                + "Excel's own computation of `" + text + "`");

            compared++;
            string expected = "=" + text;
            string substituted = expected
                .Replace("TODAY()", ReferenceLiteral, StringComparison.Ordinal)
                .Replace("NOW()", ReferenceLiteral, StringComparison.Ordinal);

            if ("=" + formula != expected && "=" + formula != substituted)
            {
                wrong.Add($"row {row}: column E holds `={formula}` where column F states `{text}`");
            }
        }

        // The control. A walk that found no formula cells would report no disagreement and pass.
        compared.ShouldBeGreaterThan(10, fixture + "/" + file + " yielded no comparable rows");

        string.Join("; ", wrong).ShouldBeEmpty(
            fixture + "/" + file + ": a row states its expression twice and the two disagree, so "
            + "the value Excel saved is not the value the engine is asked to reproduce");
    }

    /// <summary>
    /// The 1904 variant is a different date system and not a copy — FS-01 §4.4's two epochs are
    /// 1,462 days apart, and a variant that declared the same system as its sibling would measure
    /// the same thing twice.
    /// </summary>
    [Fact]
    public void The_1904_date_variant_declares_the_other_epoch_and_its_siblings_do_not()
    {
        Workbook("REC/format-eval-certify-date", "input-1904.xlsx").DateSystem
            .ShouldBe(DateSystem.Date1904);

        foreach ((string fixture, string file) in Fixtures
            .Select(row => ((string)row[0], (string)row[1]))
            .Where(static row => row.Item2 != "input-1904.xlsx"))
        {
            Workbook(fixture, file).DateSystem.ShouldBe(
                DateSystem.Date1900,
                fixture + "/" + file + " is the 1900-system half of the measurement");
        }
    }

    private static WorkbookModel Workbook(string fixture, string file) =>
        WorksheetRun.BuildFile(Path.Combine(RepoPaths.Fixture(fixture), file))
            .Workbook
            .ShouldNotBeNull();

    private static Dictionary<CellRef, CellValue> Cells(string fixture, string file)
    {
        Dictionary<CellRef, CellValue> cells = [];
        foreach (Row row in Sheet(fixture, file).Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                cells[cell.Ref] = cell.Value;
            }
        }

        return cells;
    }

    /// <summary>
    /// Every <c>f</c> element of the first worksheet, by address, read out of the PACKAGE.
    /// </summary>
    /// <param name="fixture">The fixture directory.</param>
    /// <param name="file">The workbook.</param>
    /// <returns>The formula texts.</returns>
    /// <remarks>
    /// The parsed model cannot supply these and that is deliberate rather than a gap:
    /// <see cref="CellFormula.Text"/> is "retained only when recalculation is requested (M4). M1
    /// always stores null (§4.5 rule 1)", which is FS-11 §2.1 step 4's opacity holding in the type
    /// system. Reading the part here is what <c>fs11-format-eval-certify.ps1 -Verb read</c> does,
    /// for the same reason: the question is what Excel WROTE, and no reader that deliberately
    /// forgets it can answer it.
    /// </remarks>
    private static Dictionary<string, string> Formulas(string fixture, string file)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        using ZipArchive archive = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(fixture), file));
        ZipArchiveEntry sheet = archive.GetEntry("xl/worksheets/sheet1.xml")
            .ShouldNotBeNull(fixture + "/" + file + " has no xl/worksheets/sheet1.xml");

        using Stream stream = sheet.Open();
        var document = XDocument.Load(stream);

        // Keyed by the `r` attribute verbatim rather than by a parsed CellRef: the addresses this
        // reads are the driver's own single-letter column E, so a parser would be machinery for a
        // string concatenation.
        Dictionary<string, string> formulas = new(StringComparer.Ordinal);
        foreach (XElement cell in document.Descendants(ns + "c"))
        {
            XElement? formula = cell.Element(ns + "f");
            string? reference = cell.Attribute("r")?.Value;
            if (formula is not null && reference is not null)
            {
                formulas[reference] = formula.Value;
            }
        }

        return formulas;
    }

    private static Sheet Sheet(string fixture, string file) =>
        WorksheetRun.BuildFile(Path.Combine(RepoPaths.Fixture(fixture), file)).Only.Sheet;

    private static string Text(Dictionary<CellRef, CellValue> cells, int row, int column) =>
        cells.TryGetValue(new CellRef(row, column), out CellValue? value)
            && value is CellValue.Text text
            ? string.Concat(text.Value.Runs.Select(static run => run.Text))
            : string.Empty;
}
