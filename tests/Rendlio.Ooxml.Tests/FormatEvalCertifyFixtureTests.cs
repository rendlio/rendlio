using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Model;
using Rendlio.Recalc;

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

    /// <summary>
    /// <b>The published promise and the committed rows, compared without an engine:</b> every
    /// function <c>spec/recalc-profile-v1.yaml</c>'s <c>scopes.formatting</c> names is named by a
    /// row some workbook here marks <c>certified</c>, and every function such a row names is
    /// published.
    /// </summary>
    /// <remarks>
    /// <para><b>It is not a second copy of the native lane's measurement.</b> That one
    /// (<c>FormattingProfileCertificationTests.The_published_formatting_scope_is_exactly_the_functions_a_passing_row_certifies</c>)
    /// builds its set from the rows the engine ACTUALLY reproduced, needs the Rust shim, and runs
    /// only under <c>dotnet test native/native.sln</c>. This builds the same set from the
    /// <c>verdict</c> column, which is a fact about committed bytes and costs a workbook read. The
    /// lane is what joins the two — it asserts, row by row, that the column equals the
    /// measurement — so the pair is a closed loop with one half of it reachable on every change.</para>
    /// <para><b>What it closes.</b> The only other gate inside <c>rendlio.sln</c> that reads the
    /// published scope is
    /// <c>RecalcProfileTests.Every_published_entry_carries_arg_forms_and_a_certification_fixture_that_exists</c>,
    /// and it resolves <c>certifiedBy</c> as far as the DIRECTORY — its own remarks say so. So a
    /// function added to the scope with a <c>certifiedBy</c> naming a real fixture directory and no
    /// row behind it passes every gate the tree takes on every change, while FS-11 §2.7 (c) row
    /// 1 — which reads this promise — stops refusing the rules that name it. That is the
    /// uncertified published promise §6 rule 1 forbids, and until this row it was invisible outside
    /// a lane almost nothing runs.</para>
    /// </remarks>
    [Fact]
    public void The_published_scope_is_exactly_the_functions_a_certified_row_names()
    {
        SortedSet<string> certified = new(StringComparer.OrdinalIgnoreCase);
        int walked = 0;
        foreach (CertificationRow row in Rows())
        {
            walked++;
            if (row.Verdict != "certified")
            {
                continue;
            }

            foreach (string function in row.Functions)
            {
                certified.Add(function);
            }
        }

        // The control. Everything below is quantified over the rows the walk found, so a walk that
        // found none would report no difference against an empty scope and measure nothing at all.
        // The number is the theory rows' own, which `Every_row_states_its_expression_twice_and_the
        // _two_agree` holds each fixture to separately.
        walked.ShouldBe(DeclaredRows, "the walk did not reach every committed certification row");
        certified.ShouldNotBeEmpty("no committed row is marked certified");

        IReadOnlySet<string> published =
            RecalcProfile.Published.FunctionsInScope(RecalcProfile.FormattingScope);

        string[] uncertified =
            [.. published.Where(name => !certified.Contains(name)).Order(StringComparer.Ordinal)];
        string[] unpublished =
            [.. certified.Where(name => !published.Contains(name)).Order(StringComparer.Ordinal)];

        string.Join(", ", uncertified).ShouldBeEmpty(
            "spec/recalc-profile-v1.yaml publishes functions no committed row certifies. FS-11 §6 "
            + "rule 1: a function enters a scope only with at least one certification fixture, so "
            + "these are promises nothing in the tree stands behind");

        string.Join(", ", unpublished).ShouldBeEmpty(
            "these functions have a row marked certified and are NOT published, so FS-11 §2.7 (c) "
            + "row 1 refuses every rule naming one while the fixture says the engine gets it right. "
            + "Either publish them or move the row's verdict");
    }
    /// <summary>
    /// <b>Every published entry's <c>certifiedBy</c> anchor resolves to the row it names, and that
    /// row certifies that function.</b> The profile's header says the pointer is walkable — "so the
    /// promise can be walked back to the bytes that earned it" — and this is that walk.
    /// </summary>
    /// <remarks>
    /// <para><b>What the set-equality row above cannot see.</b>
    /// <see cref="The_published_scope_is_exactly_the_functions_a_certified_row_names"/> compares two
    /// SETS, so it is satisfied by any permutation of the pointers: every anchor could name a real
    /// row of a real workbook, none of them the row that earned the entry, and both sides of that
    /// equality would still match. <c>RecalcProfileTests</c>' shape census resolves the anchor as
    /// far as the DIRECTORY and says so. So the row number — sixty-four of them, hand-written into
    /// an <c>EmbeddedResource</c> that ships to consumers — was the one part of FS-11 §6's
    /// <c>certifiedBy</c> contract nothing measured.</para>
    /// <para><b>The failure it is for is not hypothetical.</b> An anchor is a 1-based SHEET row, so
    /// re-authoring a workbook shifts every anchor below an inserted row. A gain or loss of rows is
    /// caught by <see cref="Every_row_states_its_expression_twice_and_the_two_agree"/>'s per-fixture
    /// count; an insert paired with a delete is not, and neither is a transposed digit at authoring
    /// time. Either leaves the published promise pointing at bytes that certify something else,
    /// with every gate in the tree green.</para>
    /// <para><b>The anchor grammar, and where the 1904 variant sits.</b> An anchor is
    /// <c>&lt;fixture-directory&gt;#row&lt;N&gt;</c> and names the family's <c>input.xlsx</c>:
    /// <c>input-1904.xlsx</c> carries "the same rows under the 1904 date system" (its README) and is
    /// a re-measurement of rows the primary workbook already states, never the thing an entry is
    /// certified by. An anchor that meant the variant would have to say so, and this row is what
    /// would fail if one silently did.</para>
    /// <para>Anchors in <c>notes</c> ride along under the weaker rule they earn: a note points at a
    /// row to say what is NOT certified (<c>SUM</c> over a whole column, <c>DATEVALUE</c> over text
    /// that is not a date), so the row has to exist and to name the function while its verdict is
    /// the note's business rather than this row's.</para>
    /// </remarks>
    [Fact]
    public void Every_published_entrys_certifiedBy_anchor_resolves_to_the_row_that_certifies_it()
    {
        var index = Rows().ToDictionary(row => (row.Fixture, row.Number));

        // The control on the index, before anything is looked up in it: a walk that stopped early
        // would turn every anchor below the stop into a "no such row" and name the profile for a
        // fixture's defect. The count is the theory rows' own.
        index.Count.ShouldBe(DeclaredRows, "the walk did not reach every committed certification row");

        IReadOnlyList<ProfileFunction> published =
            RecalcProfile.Published.Scopes[RecalcProfile.FormattingScope];

        published.ShouldNotBeEmpty("an empty scope would resolve no anchors and assert nothing");

        int resolved = 0;
        List<string> broken = [];
        foreach (ProfileFunction entry in published)
        {
            if (Resolve(index, entry.CertifiedBy) is not CertificationRow row)
            {
                broken.Add($"{entry.Name}: certifiedBy '{entry.CertifiedBy}' names no committed row");
                continue;
            }

            resolved++;

            if (!row.Functions.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
            {
                broken.Add(
                    $"{entry.Name}: certifiedBy '{entry.CertifiedBy}' resolves to {row.Fixture} row "
                    + $"{row.Number.ToString(CultureInfo.InvariantCulture)}, whose functions column "
                    + $"names {Named(row)} — so the published entry points at a row that certifies "
                    + "something else");
            }
            else if (row.Verdict != "certified")
            {
                broken.Add(
                    $"{entry.Name}: certifiedBy '{entry.CertifiedBy}' resolves to a row whose "
                    + $"verdict is '{row.Verdict}'. FS-11 §6 rule 1 admits a function on a row that "
                    + "PASSED, so this entry is published on a measured mismatch");
            }

            foreach (string anchor in Anchors(entry.Notes))
            {
                if (Resolve(index, anchor) is not CertificationRow cited)
                {
                    broken.Add($"{entry.Name}: its notes cite '{anchor}', which names no committed row");
                }
                else if (!cited.Functions.Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
                {
                    broken.Add(
                        $"{entry.Name}: its notes cite '{anchor}', which resolves to a row naming "
                        + $"{Named(cited)} rather than {entry.Name}");
                }
            }
        }

        resolved.ShouldBe(
            published.Count,
            "every published entry's certifiedBy has to resolve to a committed certification row — "
            + "FS-11 §6 rule 1's fixture, at the row the profile names");

        string.Join("\n  ", broken).ShouldBeEmpty(
            "spec/recalc-profile-v1.yaml's `certifiedBy` is how a reader walks the published promise "
            + "back to the bytes that earned it, and this file is an EmbeddedResource that ships to "
            + "consumers. An anchor naming the wrong row is a published falsehood no other gate "
            + "reads.\n  " + string.Join("\n  ", broken));
    }

    /// <summary>
    /// The document's own header states the size of the scope it publishes, and names the two
    /// functions it deliberately leaves out — all three claims measured against the data below them.
    /// </summary>
    /// <remarks>
    /// <para><b>The header is shipped text.</b> <c>spec/recalc-profile-v1.yaml</c> is an
    /// <c>EmbeddedResource</c> of <c>Rendlio.Recalc</c> (FS-00 §3 R3 — the promise the engine
    /// refuses against and the promise that is published are one artefact), so this prose travels
    /// into the package a consumer installs. A cardinal in it that stopped being true would be a
    /// published falsehood rather than a stale comment.</para>
    /// <para>Nothing here restates which functions are in the scope — that is the measurement, and
    /// <c>RecalcProfileTests</c> gives the reason it is not written down twice. This asserts only
    /// that the file's prose agrees with the file's data, so both sides move together and the row
    /// cannot itself go stale.</para>
    /// <para>The registry cardinal in the same sentence — "the registry carries 409 names" — is
    /// deliberately NOT pinned here: it is a property of the shim, no assembly in
    /// <c>rendlio.sln</c> can read it, and the native lane's own control asserts a lower bound
    /// rather than that number.</para>
    /// </remarks>
    [Fact]
    public void The_profiles_own_header_states_the_size_of_the_scope_it_publishes()
    {
        IReadOnlySet<string> published =
            RecalcProfile.Published.FunctionsInScope(RecalcProfile.FormattingScope);
        published.ShouldNotBeEmpty();

        string text = File.ReadAllText(
            Path.Combine(RepoPaths.Root, RecalcProfile.SourcePath.Replace('/', Path.DirectorySeparatorChar)));

        text.ShouldContain(
            "THE FORMATTING SCOPE IS THE " + Spelled(published.Count).ToUpperInvariant() + " FUNCTIONS BELOW",
            Case.Sensitive,
            "the header's spelled cardinal and scopes.formatting disagree");

        text.ShouldContain(
            "this scope carries " + published.Count.ToString(CultureInfo.InvariantCulture) + ",",
            Case.Sensitive,
            "the header's digit cardinal and scopes.formatting disagree");

        text.ShouldContain(
            "because " + published.Count.ToString(CultureInfo.InvariantCulture) + " is what phase 3e",
            Case.Sensitive,
            "the header states the cardinal twice in one sentence and the second one disagrees");

        // The deliberately-absent pair, both halves of it. Naming them in the prose and leaving
        // them out of the data are one claim, and a change that did either without the other would
        // publish a promise the document argues against. ROUNDUP's absence is also what keeps
        // `FormattingPreflightTests.A_function_outside_the_formatting_scope_is_refused_by_Rendlio`
        // from becoming a test of an invented name.
        foreach (string absent in new[] { "ROUNDUP", "IFNA" })
        {
            text.ShouldContain(
                absent,
                Case.Sensitive,
                "the header names the functions it deliberately omits and no longer names " + absent);

            published.ShouldNotContain(
                absent,
                "the header says " + absent + " is NOT in this scope and the scope carries it");
        }
    }

    /// <summary>
    /// FS-11 §6's run sentence states this fixture set's census, and the census is these bytes.
    /// </summary>
    /// <remarks>
    /// "six family workbooks and a 1904 variant, 181 rows, 64 functions certified and ten rows
    /// measured as mismatches" is a normative document's count of a tree it does not live in, which
    /// is the shape that decays on its own: a row added to a family workbook, or a verdict moved
    /// from <c>not-certified</c> to <c>certified</c> after the tolerance question of FS-11 OPEN-9
    /// is settled, moves all three numbers and nothing would have said so. Reading a foreign FS
    /// module by path is the tree's established way of holding one (FS-00 §15 rule 3 keeps the
    /// document and its gate in one change).
    /// </remarks>
    [Fact]
    public void The_run_sentence_in_FS_11_states_the_census_these_fixtures_hold()
    {
        int rows = 0;
        int mismatches = 0;
        SortedSet<string> certified = new(StringComparer.OrdinalIgnoreCase);
        foreach (CertificationRow row in Rows())
        {
            rows++;
            if (row.Verdict == "certified")
            {
                foreach (string function in row.Functions)
                {
                    certified.Add(function);
                }
            }
            else
            {
                mismatches++;
            }
        }

        rows.ShouldBe(DeclaredRows, "the walk did not reach every committed certification row");

        string text = File.ReadAllText(
            Path.Combine(RepoPaths.Root, "docs", "FS", "FS-11-recalculation.md"));

        text.ShouldContain(
            rows.ToString(CultureInfo.InvariantCulture) + " rows, "
            + certified.Count.ToString(CultureInfo.InvariantCulture) + " functions certified and "
            + Spelled(mismatches) + " rows measured as mismatches",
            Case.Sensitive,
            "FS-11 §6's phase 3e run sentence counts these fixtures and its count has moved");
    }

    /// <summary>One certification row, as the committed bytes state it.</summary>
    /// <param name="Fixture">The workbook it came from, for a message.</param>
    /// <param name="Number">The 1-based sheet row.</param>
    /// <param name="Verdict">Column H.</param>
    /// <param name="Functions">Column G, split; empty for an operator row or an open spelling.</param>
    private readonly record struct CertificationRow(
        string Fixture,
        int Number,
        string Verdict,
        IReadOnlyList<string> Functions);

    /// <summary>The certification row count the theory rows above declare, summed.</summary>
    private static int DeclaredRows => Fixtures.Sum(row => (int)row[2]);

    /// <summary>Every certification row of every committed workbook, in fixture then sheet order.</summary>
    /// <returns>The rows.</returns>
    private static IEnumerable<CertificationRow> Rows()
    {
        foreach ((string fixture, string file) in Fixtures.Select(row => ((string)row[0], (string)row[1])))
        {
            Dictionary<CellRef, CellValue> cells = Cells(fixture, file);
            for (int number = 2; Text(cells, number, TextColumn).Length > 0; number++)
            {
                yield return new CertificationRow(
                    fixture + "/" + file,
                    number,
                    Text(cells, number, VerdictColumn),
                    [
                        .. Text(cells, number, FunctionsColumn)
                            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    ]);
            }
        }
    }

    /// <summary>
    /// A cardinal below one hundred in the English both documents write it in.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>Its name, lower case and hyphenated.</returns>
    /// <remarks>
    /// Written out rather than asserted as a literal, so the assertion states the MEASURED number
    /// in the form the prose uses instead of quoting a constant that is true today. A count outside
    /// the range is a fixture set that has grown past anything this helper should be guessing at.
    /// </remarks>
    private static string Spelled(int value)
    {
        string[] ones =
        [
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
            "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen",
            "eighteen", "nineteen",
        ];

        string[] tens =
            ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

        value.ShouldBeInRange(0, 99, "this helper names cardinals below one hundred");

        return value < 20 ? ones[value]
            : value % 10 == 0 ? tens[value / 10]
            : tens[value / 10] + "-" + ones[value % 10];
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

    /// <summary>
    /// Looks one <c>certifiedBy</c>-grammar anchor up in the committed rows.
    /// </summary>
    /// <param name="index">Every certification row, keyed by workbook and sheet row.</param>
    /// <param name="anchor">
    /// <c>&lt;fixture-directory&gt;#row&lt;N&gt;</c>, as FS-11 §6 writes it.
    /// </param>
    /// <returns>The row, or <see langword="null"/> when the anchor names none.</returns>
    /// <remarks>
    /// A malformed anchor and an anchor naming a row that is not there both come back
    /// <see langword="null"/>, deliberately: to a reader following the pointer they are the same
    /// dead end, and the caller's message says the anchor rather than guessing which half broke.
    /// The workbook is always the family's <c>input.xlsx</c> — see the caller's remarks on the 1904
    /// variant.
    /// </remarks>
    private static CertificationRow? Resolve(
        IReadOnlyDictionary<(string Fixture, int Number), CertificationRow> index, string anchor)
    {
        string[] parts = anchor.Split('#');
        if (parts.Length != 2
            || !parts[1].StartsWith("row", StringComparison.Ordinal)
            || !int.TryParse(
                parts[1].AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
        {
            return null;
        }

        return index.TryGetValue((parts[0] + "/input.xlsx", number), out CertificationRow row)
            ? row
            : null;
    }

    /// <summary>
    /// The anchors a <c>notes</c> string cites, in the order it cites them.
    /// </summary>
    /// <param name="notes">A published entry's <c>notes</c>, which is prose.</param>
    /// <returns>Each <c>&lt;directory&gt;#row&lt;N&gt;</c> token found.</returns>
    /// <remarks>
    /// Split on whitespace and trimmed of the punctuation prose puts after a reference rather than
    /// matched with a pattern: the anchors are tokens in a sentence, and a note that cites none is
    /// the common case rather than a miss.
    /// </remarks>
    private static IEnumerable<string> Anchors(string notes) =>
        notes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static token => token.Trim(',', '.', ';', ':', ')', '(', '"'))
            .Where(static token => token.Contains("#row", StringComparison.Ordinal));

    /// <summary>The functions a row's column G names, for a failure message.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The names, or a phrase saying there are none.</returns>
    private static string Named(CertificationRow row) =>
        row.Functions.Count == 0 ? "nothing (an operator row)" : string.Join("/", row.Functions);
}
