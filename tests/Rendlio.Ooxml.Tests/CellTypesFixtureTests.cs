using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/cell-types-all</c> — FS-01 §4.3's whole <c>c/@t</c> table read out of
/// the committed bytes: every type, all fourteen error literals, and each row's documented
/// failure branch.
/// </summary>
public sealed class CellTypesFixtureTests
{
    [Fact]
    public void A_shared_string_index_resolves_through_the_table()
    {
        // §4.3: "v = 0-based index". The text comes from the sst, not from the cell.
        CellText.Of(Cell("A1")).ShouldBe([ValueFixtures.SharedText]);
    }

    [Fact]
    public void A_shared_string_index_out_of_range_is_blank_and_W1017()
    {
        // §4.3: "out of range → Blank + W1017". The table holds one entry, so 99 addresses
        // nothing.
        WorksheetRunResult run = Run();

        Cell(run, "B1").Value.ShouldBe(CellValue.Blank.Instance);

        // The message names the loss and not the cell's `v` text (FS-09 §5, FS-01 §Warning
        // codes). B1's index parses, but OPEN-30 (c) routes an unparseable one to this same code,
        // so the template cannot quote either without publishing the second.
        ReportWarning warning = run.Warning(ParseWarnings.SharedStringIndexOutOfRange);
        warning.Message.ShouldBe("Shared-string index out of range; blank used.");
        warning.Message.ShouldNotContain(ValueFixtures.OutOfRangeIndex);
        warning.Location.ShouldNotBeNull().Ref.ShouldBe("B1");

        // Status skipped, not unsupported: the string is missing from the input rather than
        // beyond the engine, so it never pushes the exit code past 1 (FS-11 §2.2's distinction,
        // applied to the same species of loss).
        run.Feature(Features.F_PARSE_CellValues, FeatureStatus.Skipped)
            .Locations.Select(static location => location.Ref).ShouldContain("B1");
    }

    [Fact]
    public void A_cached_formula_string_is_one_plain_run()
    {
        // §4.3's `str` row: "plain single-run Text" — no rich-run structure to read.
        CellText.Of(Cell("C1")).ShouldBe([ValueFixtures.CachedText]);
    }

    [Fact]
    public void An_inline_string_comes_from_the_is_element()
    {
        // §4.3's `inlineStr` row: "`is` element, same structure as `si` (§5)", read through the
        // same RichTextReader — which is what records the F-PARSE-inline-strings occurrence.
        WorksheetRunResult run = Run();

        CellText.Of(Cell(run, "D1")).ShouldBe([ValueFixtures.InlineText]);
        run.Feature(Features.F_PARSE_InlineStrings, FeatureStatus.Rendered)
            .Locations.Select(static location => location.Ref).ShouldContain("D1");
    }

    [Theory]
    [InlineData("E1", true)]
    [InlineData("F1", false)]
    public void A_boolean_is_v_in_zero_one(string reference, bool expected)
    {
        Cell(reference).Value.ShouldBe(new CellValue.Boolean(expected));
    }

    [Theory]

    // §4.3's first row, both spellings: "absent or n".
    [InlineData("G1", 42.5)]
    [InlineData("H1", -125)]
    public void A_number_round_trips_through_the_invariant_culture(string reference, double expected)
    {
        Cell(reference).Value.ShouldBe(new CellValue.Number(expected));
    }

    [Fact]
    public void An_unparseable_number_is_text_and_W1019()
    {
        WorksheetRunResult run = Run();

        CellText.Of(Cell(run, "I1")).ShouldBe([ValueFixtures.UnparseableNumber]);

        // The characters render — they are on the model, asserted a line above — and the report
        // does not carry them (FS-09 §5, FS-01 §Warning codes). The location is the actionable
        // half, and it is what a reader entitled to the workbook opens.
        ReportWarning warning = run.Warning(ParseWarnings.UnparseableNumericValue);
        warning.Message.ShouldBe("Unparseable numeric value rendered as text.");
        warning.Message.ShouldNotContain(ValueFixtures.UnparseableNumber);
        warning.Location.ShouldNotBeNull().Ref.ShouldBe("I1");
    }

    [Fact]
    public void An_iso_date_becomes_a_serial_through_the_section_4_4_inverse()
    {
        // §4.3: "converted to a serial per §4.4 inverse mapping". The model holds the serial, and
        // the parts it names are the ones §4.4 delivers — the assertion FS-02 §10 will build on.
        WorksheetRunResult run = Run();

        CellValue.Number value = Cell(run, "J1").Value.ShouldBeOfType<CellValue.Number>();
        value.Value.ShouldBe(ValueFixtures.IsoDateSerial);
        DateSerial.SerialToDateParts(value.Value, DateSystem.Date1900)
            .ShouldBe(new DateParts(2026, 3, 5, 0.25));

        run.Feature(Features.F_PARSE_DateSystems, FeatureStatus.Rendered)
            .Locations.Select(static location => location.Ref).ShouldContain("J1");
    }

    [Fact]
    public void An_iso_date_before_the_epoch_stays_text_and_is_W1022()
    {
        // §4.3: "date before the system epoch … kept as Text + W1022". 1899-12-31 precedes the
        // 1900 system's first day by one.
        WorksheetRunResult run = Run();

        CellText.Of(Cell(run, "K1")).ShouldBe([ValueFixtures.IsoDateBeforeEpoch]);

        // A date is cell content like any other value, so the report names the rule and the cell
        // rather than the string (FS-09 §5, FS-01 §Warning codes).
        ReportWarning warning = run.Warning(ParseWarnings.IsoDateOutOfRange);
        warning.Message.ShouldBe("ISO date outside date-system range; rendered as text.");
        warning.Message.ShouldNotContain(ValueFixtures.IsoDateBeforeEpoch);
        warning.Location.ShouldNotBeNull().Ref.ShouldBe("K1");
        run.Feature(Features.F_PARSE_DateSystems, FeatureStatus.Approximated)
            .Locations.Select(static location => location.Ref).ShouldContain("K1");
    }

    [Fact]
    public void A_type_outside_the_table_keeps_its_characters_and_is_W2010()
    {
        // Not a row §4.3 has — FS-01 OPEN-30 (d). The reading is the table's own failure shape:
        // render the characters, report the attribute that was outside its declared set.
        WorksheetRunResult run = Run();

        CellText.Of(Cell(run, "L1")).ShouldBe([ValueFixtures.UnknownTypeValue]);
        run.Warning(ParseWarnings.UnknownEnumValue).Message.ShouldContain(ValueFixtures.UnknownCellType);
    }

    [Fact]
    public void All_fourteen_error_literals_map_to_their_own_member()
    {
        // §4.3's error row, walked in the order the FS spells it. Asserted as a whole sequence
        // rather than case by case, so a literal mapped to its neighbour cannot pass.
        WorksheetRunResult run = Run();

        IEnumerable<CellError> read = Enumerable.Range(1, ValueFixtures.ErrorLiterals.Count)
            .Select(column => Cell(run, Reference(column, 2)).Value.ShouldBeOfType<CellValue.Error>().Value);

        read.ShouldBe(
        [
            CellError.Null,
            CellError.Div0,
            CellError.Value,
            CellError.Ref,
            CellError.Name,
            CellError.Num,
            CellError.NA,
            CellError.GettingData,
            CellError.Spill,
            CellError.Calc,
            CellError.Field,
            CellError.Connect,
            CellError.Blocked,
            CellError.Python,
        ]);
    }

    [Fact]
    public void The_fixture_walks_the_same_literals_the_reader_knows()
    {
        // The fixture's own claim — "a literal added to §4.3 shows up as a missing cell rather
        // than as a silently untested row" — only holds if the two lists are tied together. They
        // are two independent transcriptions of §4.3's table on purpose (a fixture generated from
        // the reader could not catch the reader being wrong), so this is what makes the pair a
        // pair: add a literal to Errors.Rows alone, or to the fixture alone, and this goes red.
        ValueFixtures.ErrorLiterals.ShouldBe(Errors.Literals);
        Errors.Literals.Count.ShouldBe(14);
    }

    [Fact]
    public void An_error_literal_outside_the_fourteen_is_Unknown_and_W1018()
    {
        // §4.3: "anything else → Unknown, rendered as the literal text, W1018". The literal is on
        // the model, not only in the warning — OPEN-30 (e), settled — so this asserts the whole
        // value rather than the kind: an Unknown that lost its text is a different record and
        // fails here, which is what makes FS-02 §13's composition buildable from the parse alone.
        WorksheetRunResult run = Run();

        Cell(run, Reference(ValueFixtures.ErrorLiterals.Count + 1, 2))
            .Value.ShouldBe(
                new CellValue.Error(CellError.Unknown, ValueFixtures.UnknownErrorLiteral));
        // And the warning does *not* carry it. That is the point of OPEN-30 (e)'s carrier read
        // together with FS-09 §5: the literal reaches FS-02 §13 on the value, where it renders,
        // and leaves the compat report — which a diagnose run publishes without rendering
        // anything — with the rule and the location only (FS-01 §Warning codes).
        ReportWarning warning = run.Warning(ParseWarnings.UnknownErrorLiteral);
        warning.Message.ShouldBe("Unknown error literal rendered as text.");
        warning.Message.ShouldNotContain(ValueFixtures.UnknownErrorLiteral);

        // And the status the row now states: approximated, because nothing measures what Excel
        // would display for a literal it refuses to load (§4.3's `e` row, OPEN-30 (e)).
        run.Feature(Features.F_PARSE_CellValues, FeatureStatus.Approximated)
            .Locations.Select(static location => location.Ref)
            .ShouldContain(Reference(ValueFixtures.ErrorLiterals.Count + 1, 2));
    }

    [Fact]
    public void Nothing_in_this_fixture_is_the_unsupported_class()
    {
        // §4.3's failure branches are all `approximated` or `skipped` — the file's content is
        // rendered, inexactly or not at all, and FS-01 §7 reserves `unsupported` for content that
        // would print and does not. The fixture therefore carries no `c/@ph`: §4.9 makes that flag
        // on a rendered cell "displayed", which is W1025 at warn plus F-PARSE-phonetic
        // `unsupported` and exit 2 — a verdict that would swamp every assertion here and say
        // nothing about §4.3. `DetectOnlyContentTests` pins it where it belongs.
        WorksheetRunResult run = Run();

        run.Has(ParseWarnings.PhoneticGuidePresent).ShouldBeFalse();
        run.Only.Sheet.Detections.Phonetic.ShouldBeFalse();
        run.Features.ShouldAllBe(static entry => entry.Status != FeatureStatus.Unsupported);
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Each_failure_branch_warns_exactly_once()
    {
        // One cell each, so a reader that reported per row, per sheet or twice per cell fails
        // here rather than in a fixture that happens to have one of everything.
        WorksheetRunResult run = Run();

        run.Count(ParseWarnings.SharedStringIndexOutOfRange).ShouldBe(1);
        run.Count(ParseWarnings.UnparseableNumericValue).ShouldBe(1);
        run.Count(ParseWarnings.IsoDateOutOfRange).ShouldBe(1);
        run.Count(ParseWarnings.UnknownErrorLiteral).ShouldBe(1);
        run.Count(ParseWarnings.UnknownEnumValue).ShouldBe(1);

        // Nothing in this sheet is a formula, so FS-11's codes have nothing to say about it.
        run.Has(Recalc.RecalcWarnings.MissingCachedResult).ShouldBeFalse();
        run.Has(Recalc.RecalcWarnings.ValuesMayBeStale).ShouldBeFalse();
        run.Formulas.ShouldBe(new FormulaReport(0, 0, RecalcMode.Off, null));
    }

    [Fact]
    public void The_sheet_records_one_rendered_occurrence_for_its_values()
    {
        // FS-09 §3 shows `rendered` in diagnose mode only, and §4.3's faithful half is recorded
        // once for the sheet rather than once per cell — a count of the workbook is not a fact
        // about the feature.
        Run().Feature(Features.F_PARSE_CellValues, FeatureStatus.Rendered).Count.ShouldBe(1);
    }

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(ValueFixtures.CellTypesAll));

    private static Cell Cell(string reference) => Cell(Run(), reference);

    private static Cell Cell(WorksheetRunResult run, string reference) =>
        run.Only.Sheet.Rows.SelectMany(static row => row.Cells)
            .Single(cell => string.Equals(cell.Ref.ToA1(), reference, StringComparison.Ordinal));

    private static string Reference(int column, int row) => new CellRef(row, column).ToA1();
}
