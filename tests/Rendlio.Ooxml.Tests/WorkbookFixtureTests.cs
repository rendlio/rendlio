using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The two committed fixtures for <c>xl/workbook.xml</c>: <c>PARSE/workbook-sheets</c> (§4.1's
/// sheet list, §4.5 rule 4's calculation flags, §4.4's date system) and
/// <c>PARSE/defined-names-print</c> (§4.6). Each asserts the outcome FS-01's own fixture table
/// states for it.
/// </summary>
public sealed class WorkbookFixtureTests
{
    [Fact]
    public void The_sheet_list_comes_back_in_workbook_order()
    {
        WorkbookModel workbook = Sheets().Workbook.ShouldNotBeNull();

        workbook.Sheets.Select(static sheet => (sheet.Index, sheet.Name)).ShouldBe([
            (0, "Alpha"),
            (1, "Beta"),
            (2, "Gamma"),
            (3, "Chart"),
            (4, "Dialog"),
            (5, "Macro4"),
        ]);
    }

    [Fact]
    public void All_four_sheet_kinds_round_trip()
    {
        Sheets().Workbook.ShouldNotBeNull().Sheets.Select(static sheet => sheet.Kind).ShouldBe([
            SheetKind.Worksheet,
            SheetKind.Worksheet,
            SheetKind.Worksheet,
            SheetKind.Chartsheet,
            SheetKind.DialogSheet,
            SheetKind.MacroSheet,
        ]);
    }

    [Fact]
    public void All_three_visibilities_round_trip()
    {
        // Alpha carries no @state at all, so the first entry is the schema default rather than a
        // spelled "visible" — the two are asserted separately in WorkbookReaderTests.
        Sheets().Workbook.ShouldNotBeNull().Sheets.Select(static sheet => sheet.Visibility).ShouldBe([
            SheetVisibility.Visible,
            SheetVisibility.Hidden,
            SheetVisibility.VeryHidden,
            SheetVisibility.Visible,
            SheetVisibility.Visible,
            SheetVisibility.Visible,
        ]);
    }

    [Fact]
    public void The_date1904_flag_drives_the_date_system()
    {
        Sheets().Workbook.ShouldNotBeNull().DateSystem.ShouldBe(DateSystem.Date1904);
    }

    [Fact]
    public void Both_calcPr_flags_are_recorded()
    {
        WorkbookDetections detections = Sheets().Workbook.ShouldNotBeNull().Detections;

        detections.ManualCalculation.ShouldBeTrue();
        detections.FullCalcOnLoad.ShouldBeTrue();
    }

    [Fact]
    public void The_dialog_and_macro_sheet_relationship_types_are_W1009()
    {
        WorkbookRunResult result = Sheets();

        // Pinned, not endorsed. FS-01 §2.1/§2.2 list no row for the dialogsheet or xlMacrosheet
        // relationship types, so the part graph classifies both as unknown and warns — while the
        // sheet's *kind* still resolves, from the part's content type. This is the same shape as
        // OPEN-14's housekeeping parts and is recorded as FS-01 OPEN-17; the assertion exists so that
        // resolving it has to change this test on purpose.
        result.Count(ParseWarnings.UnknownPart).ShouldBe(2);
        result.Warnings
            .Where(static warning => string.Equals(warning.Code, ParseWarnings.UnknownPart, StringComparison.Ordinal))
            .ShouldAllBe(static warning => !warning.Message.Contains("chartsheets/", StringComparison.Ordinal));
        result.ExitCode.ShouldBe(1);
        result.Status.ShouldBe(ReportStatus.Warnings);
    }

    [Fact]
    public void A_print_area_union_keeps_both_rectangles()
    {
        var print = PrintNames.For(Names().Workbook.ShouldNotBeNull().DefinedNames, 0);

        print.Area.Select(static area => area.Range).ShouldBe([
            new CellRange(new CellRef(1, 1), new CellRef(40, 6)),
            new CellRange(new CellRef(1, 8), new CellRef(40, 13)),
        ]);
        print.AreaUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void Print_titles_resolve_to_one_row_range_and_one_column_range()
    {
        var print = PrintNames.For(Names().Workbook.ShouldNotBeNull().DefinedNames, 0);

        print.TitleRows.ShouldNotBeNull().Range
            .ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(2, CellRef.MaxColumn)));
        print.TitleColumns.ShouldNotBeNull().Range
            .ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 2)));
        print.TitlesUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void Print_titles_resolve_with_the_column_range_written_first()
    {
        // "at most one row range and one column range, in either order" — sheet 2's name writes
        // the columns first, and resolves to the same two slots.
        var print = PrintNames.For(Names().Workbook.ShouldNotBeNull().DefinedNames, 2);

        print.TitleColumns.ShouldNotBeNull().Range
            .ShouldBe(new CellRange(new CellRef(1, 1), new CellRef(CellRef.MaxRow, 1)));
        print.TitleRows.ShouldNotBeNull().Range
            .ShouldBe(new CellRange(new CellRef(3, 1), new CellRef(3, CellRef.MaxColumn)));
        print.TitlesUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void A_quoted_sheet_name_is_unquoted_and_its_escapes_decoded()
    {
        IReadOnlyList<DefinedName> names = Names().Workbook.ShouldNotBeNull().DefinedNames;

        PrintNames.For(names, 1).Area.ShouldHaveSingleItem().Sheet.ShouldBe("Data Sheet");
        PrintNames.For(names, 2).TitleRows.ShouldNotBeNull().Sheet.ShouldBe("It's Here");
    }

    [Fact]
    public void The_dollar_optional_form_parses_the_same_as_the_absolute_one()
    {
        // Sheet 1's print area is written 'Data Sheet'!$B$2:D10 — one corner absolute, one not.
        PrintNames.For(Names().Workbook.ShouldNotBeNull().DefinedNames, 1)
            .Area.ShouldHaveSingleItem()
            .Range.ShouldBe(new CellRange(new CellRef(2, 2), new CellRef(10, 4)));
    }

    [Fact]
    public void The_OFFSET_based_name_is_recorded_without_a_warning_of_its_own()
    {
        WorkbookRunResult result = Names();

        // `Dynamic` is an ordinary workbook name, so RE-1148's §4.6 scoping leaves it to the
        // occurrence. Asserted as the whole empty array rather than as an absent W1023, and not —
        // as this first read — by comparing the W1023 count to the number of failing print
        // built-ins in the fixture: there are none, so that comparison was 0 == 0 whatever the
        // reader did, and it would have passed with the scoping reverted. The fixture README's
        // §Intent states this same emptiness, and this is the assertion that holds it.
        result.Warnings.ShouldBeEmpty(
            "PARSE/defined-names-print carries five names that parse and one ordinary name that "
            + "does not; since RE-1148 none of the six earns a sentence, because W1023 is the two "
            + "print built-ins' and this fixture's Print_Area parses.");

        DefinedName dynamic = result.Workbook.ShouldNotBeNull().DefinedNames
            .Single(static name => string.Equals(name.Name, "Dynamic", StringComparison.Ordinal));
        dynamic.IsReferenceUnion.ShouldBeFalse();
        dynamic.Areas.ShouldBeEmpty();

        // §4.6's "keeps every name": the text survives so a later milestone can revisit the name
        // without re-reading the file, and it is retained whether or not a warning quotes it.
        dynamic.Text.ShouldBe("OFFSET(Sheet1!$A$1,0,0,10,3)");
    }

    [Fact]
    public void The_OFFSET_based_name_is_skipped_and_the_run_exits_0()
    {
        WorkbookRunResult result = Names();

        // A name that was never going to print has no visual impact, so §7 pairs it with
        // `skipped` — and since RE-1148 that is the whole of what the run says about it, so the
        // fixture's verdict is exit 0. `skipped` never reached exit 2 and now reaches nothing.
        result.Feature(Features.F_PARSE_DefinedNames, FeatureStatus.Skipped).Count.ShouldBe(1);
        result.Features.ShouldNotContain(static entry => entry.Status == FeatureStatus.Unsupported);
        result.Warnings.ShouldBeEmpty();
        result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_filter_database_name_is_recorded_and_never_used_for_print()
    {
        IReadOnlyList<DefinedName> names = Names().Workbook.ShouldNotBeNull().DefinedNames;

        DefinedName filter = names
            .Single(name => string.Equals(name.Name, DefinedName.FilterDatabase, StringComparison.Ordinal));
        filter.LocalSheetId.ShouldBe(1);
        filter.Areas.ShouldHaveSingleItem().Sheet.ShouldBe("Data Sheet");

        // "recorded and ignored" — the sheet it is scoped to has a print area of its own and no
        // titles, and _FilterDatabase contributes to neither.
        var print = PrintNames.For(names, 1);
        print.Area.Count.ShouldBe(1);
        print.TitleRows.ShouldBeNull();
        print.TitleColumns.ShouldBeNull();
        print.TitlesUnresolved.ShouldBeFalse();
    }

    [Fact]
    public void Every_defined_name_is_recorded_in_document_order()
    {
        Names().Workbook.ShouldNotBeNull().DefinedNames
            .Select(static name => (name.Name, name.LocalSheetId))
            .ShouldBe(ParseFixtures.DefinedNamesPrintNames
                .Select(static spec => (spec.Name, spec.LocalSheetId)));
    }

    [Fact]
    public void Reading_the_fixture_twice_gives_the_same_model()
    {
        WorkbookModel first = Names().Workbook.ShouldNotBeNull();
        WorkbookModel second = Names().Workbook.ShouldNotBeNull();

        // FS-01 §7: parsing is a pure function of the input bytes. Asserted member by member
        // rather than with one ShouldBe on the models, because a record's synthesised equality
        // compares an IReadOnlyList member by *reference* — two structurally identical models are
        // never Equals, and a whole-model comparison would fail while proving nothing. The
        // byte-level oracle for the model is the canonical IR serializer (FS-08 §6), not this.
        first.DateSystem.ShouldBe(second.DateSystem);
        first.Detections.ShouldBe(second.Detections);
        first.Sheets.ShouldBe(second.Sheets);
        first.DefinedNames.Select(static name => (name.Name, name.LocalSheetId, name.Text))
            .ShouldBe(second.DefinedNames.Select(static name => (name.Name, name.LocalSheetId, name.Text)));
        first.DefinedNames.SelectMany(static name => name.Areas)
            .ShouldBe(second.DefinedNames.SelectMany(static name => name.Areas));
    }

    private static WorkbookRunResult Sheets() =>
        WorkbookRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.WorkbookSheets));

    private static WorkbookRunResult Names() =>
        WorkbookRun.BuildFile(RepoPaths.FixtureInput(ParseFixtures.DefinedNamesPrint));
}
