using System.Globalization;
using System.Text.Json.Nodes;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The four sheet-export fixtures, observed on real workbooks: FS-10 §2's <c>--sheets</c> over
/// hidden sheets, <c>--active-sheet</c>, <c>--range</c> and <c>--split-sheets</c>.
/// </summary>
/// <remarks>
/// <para>
/// Each fixture's README carries its row table, and every row of it is live here. What the four have
/// in common is that none of them can be answered from argv: every one is a claim about which sheets
/// a run printed, which rectangles of them, or how many documents it wrote — so each row runs a
/// conversion and reads the report back.
/// </para>
/// <para>
/// Driven in process through <see cref="RendlioCli.Run(IReadOnlyList{string}, TextWriter)"/>, like
/// every other usage-error test in this project: what is asserted is the verdict the binary
/// computes, and <c>CliProcessContractTests</c> owns the claim that the process returns it.
/// </para>
/// </remarks>
public sealed class SheetExportFixtureTests
{
    /// <summary>FS-10 §4 row 3 — invalid input or invalid usage. No output.</summary>
    private const int InvalidUsage = 3;

    /// <summary>
    /// FS-10 §4 row 1 — output written, and the report has warnings. What every converting row here
    /// gets: the generated workbooks request Calibri (W5002, FS-06 §3).
    /// </summary>
    private const int Warnings = 1;

    /// <summary>FS-10 §4 row 0 — the document is written and the report carries no warning.</summary>
    private const int Success = 0;

    /// <summary>
    /// FS-10 §4 row 2 — output written, and the report lists unsupported entries. What the three
    /// rows over the dropped-element workbook get: FS-01 <b>OPEN-20</b> reports the element it drops
    /// as <c>F-PARSE-Workbook</c> <c>unsupported</c>, and that outranks the warnings above.
    /// </summary>
    private const int UnsupportedContent = 2;

    /// <summary>FS-10 §4 row 6 — an internal error, with nothing written.</summary>
    /// <remarks>
    /// What a destination that passes <c>OutputDestination</c>'s check and then refuses the write
    /// ends as: <c>PartialOutputScope</c> raises the operating system's exception from inside the
    /// pipeline and FS-12 §10.3's classifier has no third terminal condition to reach for without a
    /// W-code. <b>FS-12 OPEN-10 (b)</b> is that decision, recorded and open;
    /// <c>OutputDestination</c>'s own remarks carry it.
    /// </remarks>
    private const int InternalError = 5;

    private const string Prefix = "rendlio-sheet-export-";

    // ---- LAY/hidden-sheet-selection ---------------------------------------------------------

    [Fact]
    public void The_default_selection_skips_the_hidden_sheets_and_the_report_says_which()
    {
        // Row 1. FS-03 §4.3's default is "all VISIBLE worksheets", and FS-09 §2's `hidden` is what
        // makes the two facts separable in a report: a sheet can be unprinted because it was hidden
        // or because it was excluded, and `printed` alone cannot say which.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(SheetExportFixtures.HiddenSheetSelection, output);

        run.ExitCode.ShouldBe(Warnings);
        Pages(output).ShouldBe(2);
        Printed(output).ShouldBe(["Visible", "Second"]);
        Hidden(output).ShouldBe(["Hidden", "VeryHidden"]);
    }

    [Theory]
    [InlineData("Hidden")]
    [InlineData("VeryHidden")]
    public void A_sheet_named_in_sheets_prints_even_when_the_workbook_hides_it(string sheet)
    {
        // Rows 2 and 3 — FS-10 §2's ruling on OPEN-18(a), and the reason FS-09 §2 gained `hidden`:
        // `hidden: true` WITH `printed: true` is the shape the ruling produces, and it is a shape no
        // report could carry before the field existed.
        //
        // Both states, because §2's rule is about a sheet the workbook hides and does not
        // distinguish `hidden` from `veryHidden` — an implementation that admitted one and not the
        // other would pass a single-row version of this test.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(SheetExportFixtures.HiddenSheetSelection, output, "--sheets", sheet);

        run.ExitCode.ShouldBe(Warnings);
        output.ShouldBeADocument();
        Pages(output).ShouldBe(1);
        Printed(output).ShouldBe([sheet]);

        Row(output, sheet)["hidden"]!.GetValue<bool>().ShouldBeTrue(
            "the sheet is still hidden in the workbook — the flag selected it, it did not un-hide "
            + "anything, and FS-09 §2 publishes both facts.");
    }

    [Fact]
    public void A_hidden_sheet_the_selection_does_not_name_still_prints_nothing()
    {
        // Row 4, and row 2's control. Without it, row 2 would also pass an implementation that
        // ignored --sheets and printed every sheet of the workbook.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(SheetExportFixtures.HiddenSheetSelection, output, "--sheets", "Visible");

        run.ExitCode.ShouldBe(Success);
        Printed(output).ShouldBe(["Visible"]);
        Row(output, "Hidden")["printed"]!.GetValue<bool>().ShouldBeFalse(
            "FS-10 §2's ruling is that a NAMED hidden sheet prints, not that hidden sheets print.");
    }

    [Fact]
    public void The_selection_selects_and_never_orders()
    {
        // Row 5 — FS-10 OPEN-18(b), the half that is still open, shipped as "the list selects and
        // never orders". Asserted against the DISPLAY LIST and not a page count: two orders of one
        // selection produce two pages either way, so only the content in its order can tell
        // "workbook order" from "the order typed".
        //
        // The IR and not the PDF, because the PDFs deliberately differ — and that difference is the
        // cost OPEN-18(b)'s row states outright: "two runs naming the same sheets in two orders
        // reach a byte-identical document under two different §7.1 canonical forms, and so under
        // two different FS-07 §8.2 document IDs". The `sheets` row of the echo is the names as
        // given, so the two spellings hash differently. FS-08's canonical IR is the artefact that
        // carries what was drawn without carrying what it was asked for.
        using var forwards = new DocumentOutput(Prefix);
        using var backwards = new DocumentOutput(Prefix);

        Convert(
            SheetExportFixtures.HiddenSheetSelection,
            forwards,
            CliGrammar.DeterministicOption,
            CliGrammar.EmitIrOption,
            forwards.IrPath,
            "--sheets",
            "Visible,Second").ExitCode.ShouldBe(Warnings);

        Convert(
            SheetExportFixtures.HiddenSheetSelection,
            backwards,
            CliGrammar.DeterministicOption,
            CliGrammar.EmitIrOption,
            backwards.IrPath,
            "--sheets",
            "Second,Visible").ExitCode.ShouldBe(Warnings);

        File.ReadAllBytes(backwards.IrPath).ShouldBe(
            File.ReadAllBytes(forwards.IrPath),
            "FS-10 OPEN-18(b) ships as 'the list selects and never orders': the walk is over the "
            + "workbook and asks each sheet whether the selection names it, so the two spellings "
            + "are one selection and lay out one document.");

        // And the stated cost, pinned so that a later ruling on (b) has to move it deliberately.
        backwards.Bytes.ShouldNotBe(
            forwards.Bytes,
            "the two documents are identical page for page and differ in their FS-07 §8.2 /ID, "
            + "because §7.1 echoes `sheets` as given. That is the cost OPEN-18(b)'s row records, "
            + "and it is a fact about this build rather than an accident.");
    }

    [Fact]
    public void The_two_halves_of_OPEN_18_compose()
    {
        // Row 6: both hidden sheets named at once, printed, and in the workbook's order rather than
        // the list's. Neither half alone says what happens when they meet.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(
            SheetExportFixtures.HiddenSheetSelection,
            output,
            "--sheets",
            "VeryHidden,Hidden");

        run.ExitCode.ShouldBe(Warnings);
        Pages(output).ShouldBe(2);
        Printed(output).ShouldBe(["Hidden", "VeryHidden"]);
    }

    // ---- LAY/cli-active-sheet ---------------------------------------------------------------

    [Fact]
    public void Without_the_flag_the_whole_workbook_prints()
    {
        // Row 1, and the fixture's other half: FS-10 §2's DEFAULT mirrors Excel's
        // Workbook.ExportAsFixedFormat, which exports the whole workbook, where the flag mirrors the
        // Save-as-PDF dialog. Two Excel defaults, both real, and this is the control that keeps them
        // distinguishable — a flag that did nothing would pass the row below on a one-sheet book.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(SheetExportFixtures.ActiveSheet, output);

        run.ExitCode.ShouldBe(Warnings);
        Pages(output).ShouldBe(3);
        Printed(output).ShouldBe(["First", "Middle", "Last"]);
    }

    [Fact]
    public void Active_sheet_prints_exactly_the_activeTab_sheet()
    {
        // Row 2. The fixture's @activeTab is 1 — neither the first index nor the last — so an
        // implementation that fell back to 0, or that read the sheet count, prints a different
        // sheet rather than the same one by luck.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(SheetExportFixtures.ActiveSheet, output, CliGrammar.ActiveSheetOption);

        run.ExitCode.ShouldBe(Warnings);
        output.ShouldBeADocument();
        Pages(output).ShouldBe(1);
        Printed(output).ShouldBe(["Middle"]);

        Echo(output)["activeSheet"]!.GetValue<bool>().ShouldBeTrue(
            "FS-10 §7.1 carries every §2 row, and this one is a boolean because which sheet it "
            + "resolved to is the workbook's fact and not the command line's.");
    }

    [Fact]
    public void Active_sheet_and_sheets_are_refused_together()
    {
        // Row 3 — FS-10 OPEN-24. Refused rather than given a precedence, because §2 states none and
        // the three readings a user could expect print different documents.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(
            SheetExportFixtures.ActiveSheet,
            output,
            CliGrammar.ActiveSheetOption,
            "--sheets",
            "First");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(CliGrammar.ActiveSheetOption, Case.Sensitive);
        run.Diagnostics.ShouldContain(CliGrammar.SheetsOption, Case.Sensitive);
        output.ShouldBeEmpty("FS-10 §4's exit-3 row writes no output.");
    }

    [Fact]
    public void An_activeTab_past_the_last_sheet_is_exit_3_naming_the_index_and_the_count()
    {
        // Row 4. FS-10 §2: "an @activeTab that names no sheet of the workbook is exit 3 naming the
        // index and the sheet count; it is never silently taken as 0", which is FS-00 §3 R2 — a run
        // that printed a sheet the user did not ask for is the substitution the rule exists to
        // prevent. Refused as soon as PARSE has read a sheet list, so nothing is laid out.
        //
        // Against a workbook built here rather than the committed one: a fixture carrying a stale
        // @activeTab would be a package making a claim about a broken file, and the row is about
        // what the flag does with one.
        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithActiveTab(7));
        using var output = new DocumentOutput(Prefix);

        CliRun run = ConvertFile(workbook.Path, output, CliGrammar.ActiveSheetOption);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("names sheet 7", Case.Sensitive);
        run.Diagnostics.ShouldContain("3 sheets", Case.Sensitive);
        output.ShouldBeEmpty("FS-10 §4's exit-3 row writes no output.");
    }

    [Fact]
    public void The_dropped_element_leaves_a_gap_the_default_selection_prints_across()
    {
        // The control rows 5 and 6 stand on: this variant of the fixture's workbook carries a
        // nameless `sheet` element in front of its three, which FS-01 OPEN-20 drops while
        // leaving its position standing. So the three real sheets are Sheet.Index 1, 2 and 3 in a
        // model whose list holds 3 — the one shape where "the position @activeTab names" and "a
        // position in the sheet list" are different numbers. Asserted here rather than assumed,
        // because a generator that stopped emitting the element would leave both rows below passing
        // against an ordinary workbook.
        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithDroppedSheetElement(0));
        using var output = new DocumentOutput(Prefix);

        CliRun run = ConvertFile(workbook.Path, output);

        run.ExitCode.ShouldBe(UnsupportedContent, run.Diagnostics);
        Pages(output).ShouldBe(3);
        Printed(output).ShouldBe(["First", "Middle", "Last"]);

        Report(output)["sheets"]!.AsArray()
            .Select(static sheet => sheet!["index"]!.GetValue<int>())
            .ShouldBe(
                [1, 2, 3],
                "the dropped element keeps position 0, so every sheet after it is one higher than "
                + "its place in the model's list (FS-01 OPEN-20).");
    }

    [Fact]
    public void Active_sheet_prints_the_sheet_activeTab_names_past_a_dropped_elements_gap()
    {
        // Row 5, and the regression that earned it. @activeTab is a position in workbook.xml's
        // `sheets` element — the number Sheet.Index carries — so 3 names `Last` here, the sheet the
        // row above prints. A guard that bounds-checked the value against Sheets.Count instead
        // refused this workbook outright ("it names sheet 3 of a workbook with 3 sheets"), for a
        // sheet that exists and prints.
        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithDroppedSheetElement(3));
        using var output = new DocumentOutput(Prefix);

        CliRun run = ConvertFile(workbook.Path, output, CliGrammar.ActiveSheetOption);

        run.ExitCode.ShouldBe(UnsupportedContent, run.Diagnostics);
        output.ShouldBeADocument();
        Pages(output).ShouldBe(1);
        Printed(output).ShouldBe(["Last"]);
    }

    [Fact]
    public void An_activeTab_in_a_dropped_elements_gap_names_no_sheet_and_is_refused_as_such()
    {
        // Row 6, the other half of the same regression. Position 0 is the dropped element's, so this
        // @activeTab names no sheet at all — FS-10 §2's "an @activeTab that names no sheet of the
        // workbook is exit 3 naming the index and the sheet count", taken before LAYOUT.
        //
        // The bounds check admitted it (0 < 3), spent a whole pagination, and refused with the
        // zero-selection sentence instead: the right exit code for the wrong reason, sending a user
        // to look at a selection they did not write.
        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithDroppedSheetElement(0));
        using var output = new DocumentOutput(Prefix);

        CliRun run = ConvertFile(workbook.Path, output, CliGrammar.ActiveSheetOption);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain("names sheet 0", Case.Sensitive);
        run.Diagnostics.ShouldContain("3 sheets", Case.Sensitive);
        run.Diagnostics.ShouldNotContain(
            "the selection printed no sheet",
            Case.Sensitive,
            "that refusal is taken after LAYOUT and describes a selection that narrowed to nothing. "
            + "This one is a fact about the workbook, knowable as soon as PARSE has read a sheet "
            + "list, and FS-10 §2 gives it its own sentence.");

        output.ShouldBeEmpty("FS-10 §4's exit-3 row writes no output.");
    }

    // ---- LAY/cli-range-override -------------------------------------------------------------

    [Fact]
    public void Without_the_flag_the_sheet_prints_its_stored_print_area()
    {
        // Row 1 — the control every other range row is measured against. The stored area is
        // $A$1:$B$2 over a grid running to D6, so one page.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(SheetExportFixtures.RangeOverride, output, "--sheets", "Data");

        run.ExitCode.ShouldBe(Success);
        Pages(output).ShouldBe(1);
    }

    [Fact]
    public void A_range_replaces_the_stored_print_area_and_is_not_trimmed()
    {
        // Row 2, and the row that separates all three readings of the flag at once. `A100:D300` is a
        // rectangle the sheet has no cells in, so:
        //
        //   replaced (FS-10 §2)  -> 5 pages, the override's own untrimmed extent (FS-03 §4.1)
        //   ignored              -> 1 page,  the stored $A$1:$B$2
        //   unioned              -> 6 pages, both
        //
        // A run that trimmed the override to the used range would also print 1 and be
        // indistinguishable from ignoring it, which is why the rectangle is deliberately empty.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(
            SheetExportFixtures.RangeOverride,
            output,
            "--sheets",
            "Data",
            CliGrammar.RangeOption,
            "Data!A100:D300");

        run.ExitCode.ShouldBe(Success);
        output.ShouldBeADocument();
        Pages(output).ShouldBe(
            5,
            "FS-10 §2 makes --range replace the sheet's print area, and FS-03 §4.1 does not trim an "
            + "explicit area — 1 page would be the flag ignored, 6 the flag unioned with the "
            + "file's own area.");
    }

    [Fact]
    public void Two_ranges_for_one_sheet_union_in_the_order_typed()
    {
        // Row 3. FS-03 §4.1 paginates a union's members "separately, in the order listed", so two
        // occurrences for one sheet are that sheet's areas — five pages then one, not one of the two
        // winning.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(
            SheetExportFixtures.RangeOverride,
            output,
            "--sheets",
            "Data",
            CliGrammar.RangeOption,
            "Data!A100:D300",
            CliGrammar.RangeOption,
            "Data!A1:D6");

        run.ExitCode.ShouldBe(Success);
        Pages(output).ShouldBe(6);

        Echo(output)["ranges"]!.AsArray().Select(static value => value!.GetValue<string>()).ShouldBe(
            ["Data!A100:D300", "Data!A1:D6"],
            "FS-10 §7.1 echoes this row as typed and in the order typed, because FS-03 §4.1 reads "
            + "that order — re-rendering it would erase what the echo exists to preserve.");
    }

    [Fact]
    public void A_range_for_a_sheet_outside_the_selection_is_inert()
    {
        // Row 4, and the row that separates "the qualifier selects" from "the qualifier is ignored".
        // FS-03 OPEN-21 ignores a STORED print area's qualifier; an implementation that carried that
        // across would apply Other!A1:D200 to Data and print its two hundred rows.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(
            SheetExportFixtures.RangeOverride,
            output,
            "--sheets",
            "Data",
            CliGrammar.RangeOption,
            "Other!A1:D200");

        run.ExitCode.ShouldBe(Success);
        Pages(output).ShouldBe(
            1,
            "the override names a sheet the selection excludes, so it applies to nothing — and is "
            + "not an error, because FS-10 §2 says so.");
    }

    [Fact]
    public void A_range_naming_no_sheet_of_the_workbook_exits_3()
    {
        // Row 5. Decided after PARSE, like --sheets' own unknown name: a qualifier is unknown only
        // relative to a workbook.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(
            SheetExportFixtures.RangeOverride,
            output,
            CliGrammar.RangeOption,
            "Nope!A1:B2");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("Nope", Case.Sensitive);
        run.Diagnostics.ShouldContain("case-sensitive");
        output.ShouldBeEmpty("FS-10 §4's exit-3 row writes no output.");
    }

    [Theory]
    [InlineData("A1:B2")]
    [InlineData("Data!")]
    [InlineData("Data!not-a-range")]
    public void A_range_that_is_not_a_sheet_qualified_reference_exits_3(string value)
    {
        // Row 6. Refused from argv, before the container is opened — the grammar half needs no
        // workbook — and through the same DefinedNameGrammar the pipeline uses, so what the command
        // line admits and what the run admits cannot come apart.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(SheetExportFixtures.RangeOverride, output, CliGrammar.RangeOption, value);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(CliGrammar.RangeOption, Case.Sensitive);
        run.Diagnostics.ShouldContain("Summary!A1:H40", Case.Sensitive);
        output.ShouldBeEmpty("FS-10 §4's exit-3 row writes no output.");
    }

    // ---- LAY/cli-split-sheets ---------------------------------------------------------------

    [Fact]
    public void Split_sheets_writes_one_document_per_sheet_and_one_report()
    {
        // Rows 1 and 2. The names are FS-10 §2's {stem}-{NN}-{sheet}, the index is the workbook's,
        // and `output` is a file NAME — two runs into two directories have to produce identical
        // reports, which is why FS-09 §2 keeps the directory out of it.
        using var directory = new PageDirectory(Prefix);
        using var report = new ReportFile(Prefix);
        CliRun run = ConvertInto(SheetExportFixtureRegeneration.SplitSheets, directory, report);

        run.ExitCode.ShouldBe(Warnings);
        directory.Names().ShouldBe(
        [
            "input-00-A4Landscape.pdf",
            "input-01-UnknownCode.pdf",
            "input-02-ExplicitDimensions.pdf",
            "input-03-Default.pdf",
        ]);

        JsonNode json = report.Read();
        json["pages"]!["count"]!.GetValue<int>().ShouldBe(4, "pages.count is the sum over the set.");

        json["sheets"]!.AsArray()
            .Select(static sheet => sheet!["output"]!.GetValue<string>())
            .ShouldBe(
            [
                "input-00-A4Landscape.pdf",
                "input-01-UnknownCode.pdf",
                "input-02-ExplicitDimensions.pdf",
                "input-03-Default.pdf",
            ]);

        json["options"]!["splitSheets"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public void A_split_documents_name_carries_the_workbooks_index_and_not_the_selections()
    {
        // Row 3. The whole reason §2 spells the index as the workbook's: a file's name must not move
        // when the selection does, so a script that converts a subset today and the whole book
        // tomorrow gets the same name for the same sheet.
        using var directory = new PageDirectory(Prefix);
        CliRun run = ConvertInto(
            SheetExportFixtureRegeneration.SplitSheets,
            directory,
            report: null,
            "--sheets",
            "ExplicitDimensions,Default");

        run.ExitCode.ShouldBe(Warnings);
        directory.Names().ShouldBe(["input-02-ExplicitDimensions.pdf", "input-03-Default.pdf"]);
    }

    [Fact]
    public void Split_sheets_composes_with_png()
    {
        // Row 4. Each split document is a document, so FS-07 §10.4 names its pages as it names any
        // document's — with {stem} standing for the document rather than for the input. Neither flag
        // owns the other's naming.
        using var directory = new PageDirectory(Prefix);
        CliRun run = ConvertInto(
            SheetExportFixtureRegeneration.SplitSheets,
            directory,
            report: null,
            CliGrammar.FormatOption,
            "png");

        run.ExitCode.ShouldBe(Warnings);
        directory.Names().ShouldBe(
        [
            "input-00-A4Landscape-1.png",
            "input-01-UnknownCode-1.png",
            "input-02-ExplicitDimensions-1.png",
            "input-03-Default-1.png",
        ]);
    }

    [Fact]
    public void A_raster_split_whose_pattern_has_no_stem_is_refused()
    {
        // Row 5, and the one composition rule the PDF arm does not need: without {stem} every
        // document expands to the same names and each writes over the last — a run that "succeeded"
        // having silently thrown three documents away.
        using var directory = new PageDirectory(Prefix);
        CliRun run = ConvertInto(
            SheetExportFixtureRegeneration.SplitSheets,
            directory,
            report: null,
            CliGrammar.FormatOption,
            "png",
            "--png-pattern",
            "p{page}.png");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("{stem}", Case.Sensitive);
        directory.ShouldBeEmpty();
    }

    [Fact]
    public void Split_sheets_is_refused_with_stdout()
    {
        // Row 6. One stream cannot carry several documents.
        var run = CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            Input(SheetExportFixtureRegeneration.SplitSheets),
            CliGrammar.ShortOutputOption,
            CliGrammar.StreamToken,
            CliGrammar.SplitSheetsOption,
        ]);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(CliGrammar.SplitSheetsOption, Case.Sensitive);
    }

    [Fact]
    public void Split_sheets_is_refused_with_a_page_selection()
    {
        // Row 7 — FS-10 OPEN-25. --pages selects within "the" document, and a split run has none.
        using var directory = new PageDirectory(Prefix);
        CliRun run = ConvertInto(
            SheetExportFixtureRegeneration.SplitSheets,
            directory,
            report: null,
            "--pages",
            "2");

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(CliGrammar.SplitSheetsOption, Case.Sensitive);
        run.Diagnostics.ShouldContain("--pages", Case.Sensitive);
        directory.ShouldBeEmpty();
    }

    [Fact]
    public void Split_sheets_is_refused_with_an_ir_destination()
    {
        // Row 8. --emit-ir names one file and a split run has one display list per document.
        // Refused rather than silently dropped, which is the FS-00 §3 R2 branch.
        using var directory = new PageDirectory(Prefix);
        CliRun run = ConvertInto(
            SheetExportFixtureRegeneration.SplitSheets,
            directory,
            report: null,
            CliGrammar.EmitIrOption,
            Path.Combine(directory.Path, "ir.json"));

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(CliGrammar.EmitIrOption, Case.Sensitive);
        directory.ShouldBeEmpty();
    }

    [Fact]
    public void Split_sheets_is_refused_for_a_piped_input()
    {
        // Row 9, and the only one of the four refusals that argv cannot answer: whether the input
        // has a file name is a fact ConvertCommand resolves after the reader has run, so
        // ConvertOptionsReader.SplitRefusal deliberately leaves this one to the pipeline
        // (SplitSheetsRefusedException.StemUnavailable). The other three each have an argv-level twin
        // above; this row is what makes the pipeline's guard reachable from a test at all.
        //
        // Piped through a staging directory of this suite's own, which every piping test in this
        // assembly owes: CliHost.StdinStagingPath is per-process (FS-10 OPEN-17) and one test host
        // runs every class here, so two classes piping through the default path would meet on a
        // FileShare.None handle.
        using var staging = new Staging();
        using var directory = new PageDirectory(Prefix);

        var run = CliRun.With(
            staging.Host(File.ReadAllBytes(Input(SheetExportFixtureRegeneration.SplitSheets))),
            "sheets",
            CliGrammar.Convert,
            CliGrammar.StreamToken,
            CliGrammar.ShortOutputOption,
            directory.Path,
            CliGrammar.SplitSheetsOption);

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(CliGrammar.SplitSheetsOption, Case.Sensitive);
        run.Diagnostics.ShouldContain(
            "no file name",
            Case.Sensitive,
            "the refusal has to name the cause: there is no {stem} to build the per-document names "
            + "from, which is ~~OPEN-22~~'s reading one flag over.");

        directory.ShouldBeEmpty();
        staging.ShouldBeEmpty();
    }

    [Fact]
    public void Split_sheets_is_refused_when_the_output_is_not_a_directory()
    {
        // Row 10, and its message half: -o already names a directory under --format png (OPEN-21),
        // and a --split-sheets run told about --format png would send the user looking for a flag
        // they did not pass.
        using var output = new DocumentOutput(Prefix);
        CliRun run = Convert(
            SheetExportFixtureRegeneration.SplitSheets,
            output,
            CliGrammar.SplitSheetsOption);

        run.ExitCode.ShouldBe(InvalidUsage);

        // The SENTENCE and not the whole diagnostic: an exit-3 usage error prints the convert
        // option table under it, so every flag in FS-10 §2 appears somewhere in `Diagnostics` and a
        // sweep of the whole string could not tell "the message names --format png" from "the usage
        // block lists it".
        string sentence = run.Diagnostics.Split('\n')[0];

        sentence.ShouldContain(CliGrammar.SplitSheetsOption, Case.Sensitive);
        sentence.ShouldNotContain(
            $"{CliGrammar.FormatOption} png",
            Case.Sensitive,
            "the run passed no --format, so naming it would send the user after a flag they did "
            + "not type.");
    }

    [Fact]
    public void A_split_whose_second_document_cannot_be_written_leaves_the_directory_as_it_found_it()
    {
        // Row 11 — FS-12 §10 item 2's all-or-nothing over a SET of documents rather than a set of
        // pages. Every document is written to its `.rendlio-partial` sibling and the whole set is
        // promoted at the end, so a failure on the second has to take the first back with it.
        //
        // A directory planted at the second document's final path is what makes the promotion fail:
        // it is permanent, it is every platform's (PartialOutputScopeTests uses the same instrument
        // for the same reason), and it reaches the rename rather than the write — which is the half
        // that can leave a promoted document behind. The exit code is FS-12 OPEN-10 (b)'s recorded
        // residue and not a row of FS-10 §4 this mode chose.
        using var directory = new PageDirectory(Prefix);
        string blocked = Path.Combine(directory.Path, "input-01-UnknownCode.pdf");
        Directory.CreateDirectory(blocked);

        CliRun run = ConvertInto(SheetExportFixtureRegeneration.SplitSheets, directory, report: null);

        run.ExitCode.ShouldBe(InternalError, run.Diagnostics);

        directory.Names().ShouldBeEmpty(
            "the first document was promoted and then taken back, and the other three never left "
            + "their temp files — so a set that cannot be completed leaves no document and no "
            + "'.rendlio-partial' behind.");

        Directory.Exists(blocked).ShouldBeTrue(
            "'exactly as it was found' includes what was already there: the run may not remove the "
            + "entry that refused it.");
    }

    [Fact]
    public void Every_document_of_a_deterministic_split_carries_its_own_id()
    {
        // Row 12, and the row a naive implementation fails in silence. FS-07 §8.2 derives one id per
        // RUN from the input bytes and the canonical options, both of which are the same for every
        // document of a split — so the id has to be discriminated per document (FS-10 OPEN-26) or a
        // directory of PDFs arrives that no archival consumer can tell apart, with no exit code, no
        // warning and nothing in the report to say so.
        using var directory = new PageDirectory(Prefix);
        CliRun run = ConvertInto(
            SheetExportFixtureRegeneration.SplitSheets,
            directory,
            report: null,
            CliGrammar.DeterministicOption);

        run.ExitCode.ShouldBe(Warnings);

        string[] ids =
        [
            .. directory.Names().Select(name => DocumentId(Path.Combine(directory.Path, name))),
        ];

        ids.Length.ShouldBe(4);
        ids.Distinct(StringComparer.Ordinal).Count().ShouldBe(
            4,
            "FS-10 OPEN-26 folds each document's own file name into the run's id, so four documents "
            + "of one run carry four /IDs. One shared id is the defect the row exists for.");
    }

    [Fact]
    public void A_split_run_is_byte_reproducible()
    {
        // The other half of row 12: discriminating the ids must not have cost determinism. The file
        // name is a function of the input stem, the sheet's workbook index and its name — all facts
        // of the run — so two deterministic split runs of one command line write identical bytes.
        using var first = new PageDirectory(Prefix);
        using var second = new PageDirectory(Prefix);

        ConvertInto(SheetExportFixtureRegeneration.SplitSheets, first, null, CliGrammar.DeterministicOption)
            .ExitCode.ShouldBe(Warnings);
        ConvertInto(SheetExportFixtureRegeneration.SplitSheets, second, null, CliGrammar.DeterministicOption)
            .ExitCode.ShouldBe(Warnings);

        first.Names().ShouldBe(second.Names());
        foreach (string name in first.Names())
        {
            File.ReadAllBytes(Path.Combine(second.Path, name)).ShouldBe(
                File.ReadAllBytes(Path.Combine(first.Path, name)),
                name);
        }
    }

    // ---- the split name's sheet segment (FS-10 §2) --------------------------------------------
    //
    // FS-10 §2's --split-sheets row states the name as `{stem}-{NN}-{sheet}` and then states what
    // `{sheet}` is in three clauses: "each character of \ / : * ? " < > | and each character below
    // U+0020 replaced by _", "trailing spaces and dots removed", and "the whole segment (with its
    // separating -) omitted when nothing survives". None of the four committed fixtures can reach
    // any of them — their sheets are named A4Landscape, Data, Middle and the like — so the whole
    // rule, and the FS-00 §3 R4 host-independence claim its implementation is written for, held on
    // nothing. The workbooks below are generated for the same reason the --active-sheet gap one is
    // (SheetExportFixtures.BuildWithSheets says which).
    //
    // The clause is load-bearing rather than cosmetic: a sheet name is the only part of the name a
    // workbook controls, and on Windows `<`, `>`, `"` and `|` — the four Excel's own sheet-name
    // rule admits — make the write throw rather than produce an odd name.

    [Fact]
    public void A_sheet_name_Excel_admits_but_a_file_system_does_not_is_sanitised()
    {
        // The user-reachable arm, and the one a workbook off a colleague's desktop can carry:
        // Excel forbids \ / ? * [ ] : in a sheet name and admits " < > |, all four of which are
        // illegal in a Windows file name. Each becomes _, and the report's `output` is the name on
        // disk rather than a second derivation of it.
        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithSheets(
        [
            new("Q1 <draft>", State: null, Rows: 2),
            new("Costs|2026", State: null, Rows: 2),
            new("He said \"hi\"", State: null, Rows: 2),
        ]));

        using var directory = new PageDirectory(Prefix);
        using var report = new ReportFile(Prefix);

        SplitFile(workbook.Path, directory, report).ExitCode.ShouldBe(Warnings);

        string[] written =
        [
            "input-00-Q1 _draft_.pdf",
            "input-01-Costs_2026.pdf",
            "input-02-He said _hi_.pdf",
        ];

        directory.Names().ShouldBe(written);
        report.Read()["sheets"]!.AsArray()
            .Select(static sheet => sheet!["output"]!.GetValue<string>())
            .ShouldBe(
                written,
                "FS-09 §2's `output` names the file the sheet's pages went into, so it is the "
                + "sanitised name and not the sheet's.");
    }

    [Fact]
    public void Every_character_FS_10_ss2_names_becomes_an_underscore_and_the_index_keeps_them_apart()
    {
        // The clause as §2 writes it: the nine, plus the control range, which is reachable in a
        // well-formed package only as a tab (SheetExportFixtures.Escape says why). Ten sheets whose
        // names differ in exactly that character, and which therefore all sanitise to `a_b` — so
        // this row is the replacement rule and the collision claim at once. Without `{NN}` in front
        // of the segment these would be one file written ten times, which is the failure the
        // implementation's own remarks call impossible; the ten names below are what makes that
        // more than an assertion in a comment.
        ExportSheet[] sheets =
        [
            .. "\\/:*?\"<>|\t".Select(static character => new ExportSheet($"a{character}b", null, 2, null)),
        ];

        sheets.Length.ShouldBe(10, "the nine characters §2 lists, and the control range's one reachable member.");

        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithSheets(sheets));
        using var directory = new PageDirectory(Prefix);

        SplitFile(workbook.Path, directory, report: null).ExitCode.ShouldBe(Success);

        directory.Names().ShouldBe(
        [
            .. Enumerable.Range(0, sheets.Length).Select(static index =>
                $"input-{index.ToString("D2", CultureInfo.InvariantCulture)}-a_b.pdf"),
        ]);
    }

    [Fact]
    public void A_split_documents_name_drops_the_trailing_run_of_spaces_and_dots()
    {
        // §2's second clause, and the reason it is there rather than left to the host: Windows
        // strips a trailing dot or space from a name itself, silently, so `Q1.` and `Q1` would be
        // one file on one platform and two on another — the FS-00 §3 R4 divergence the rule exists
        // to close. Removed here, so both hosts write what the report says.
        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithSheets(
        [
            new("Summary. ", State: null, Rows: 2),
            new("Q1..", State: null, Rows: 2),
            new("A.B", State: null, Rows: 2),
        ]));

        using var directory = new PageDirectory(Prefix);

        SplitFile(workbook.Path, directory, report: null).ExitCode.ShouldBe(Warnings);

        directory.Names().ShouldBe(
        [
            "input-00-Summary.pdf",
            "input-01-Q1.pdf",

            // Trailing, and only trailing: a dot inside the name is not a file-system question and
            // §2 does not touch it.
            "input-02-A.B.pdf",
        ]);
    }

    [Fact]
    public void A_sheet_name_with_nothing_left_leaves_the_index_as_the_whole_name()
    {
        // §2's third clause. `{stem}-{NN}-` would be a name ending in a separator and `..`'s two
        // sheets would both be `input-00-`, so the segment goes with its dash — and the two sheets
        // stay apart on the index alone.
        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithSheets(
        [
            new("...", State: null, Rows: 2),
            new(" ", State: null, Rows: 2),
        ]));

        using var directory = new PageDirectory(Prefix);
        using var report = new ReportFile(Prefix);

        SplitFile(workbook.Path, directory, report).ExitCode.ShouldBe(Success);

        directory.Names().ShouldBe(["input-00.pdf", "input-01.pdf"]);
        report.Read()["sheets"]!.AsArray()
            .Select(static sheet => sheet!["output"]!.GetValue<string>())
            .ShouldBe(["input-00.pdf", "input-01.pdf"]);
    }

    [Fact]
    public void A_non_ASCII_sheet_name_reaches_the_documents_name_unchanged()
    {
        // The other half of the rule, and the one a too-eager sanitiser breaks: §2 replaces the
        // nine and the control range and NOTHING else, so a workbook whose sheets are named in
        // Japanese keeps them apart. Folding non-ASCII to `_` — the shape a sanitiser written
        // against ASCII file names takes — would map all three of these onto one segment, and the
        // index prefix would hide it as three files nobody could tell apart by name.
        using var workbook = new ScratchWorkbook(SheetExportFixtures.BuildWithSheets(
        [
            new("売上", State: null, Rows: 2),
            new("Résumé", State: null, Rows: 2),
            new("Κεφάλαιο", State: null, Rows: 2),
        ]));

        using var directory = new PageDirectory(Prefix);
        using var report = new ReportFile(Prefix);

        CliRun run = SplitFile(workbook.Path, directory, report);

        // Exit 2 and not 1, and the difference is about the sheets' CONTENT rather than their
        // names: this generator writes each sheet's name into its cells too, so a workbook named in
        // Japanese is also a workbook holding Japanese, which no bundled font covers — W5006, and
        // the .notdef placeholders of FS-06 §6.7, which FS-10 §4 row 2 ranks above the warnings
        // every row here carries. The documents are written all the same, which is the point: an
        // unsupported glyph is not a reason to leave the set unnamed.
        run.ExitCode.ShouldBe(UnsupportedContent, run.Diagnostics);

        directory.Names().ShouldBe(
        [
            "input-00-売上.pdf",
            "input-01-Résumé.pdf",
            "input-02-Κεφάλαιο.pdf",
        ]);

        report.Read()["sheets"]!.AsArray()
            .Select(static sheet => sheet!["output"]!.GetValue<string>())
            .ShouldBe(
            [
                "input-00-売上.pdf",
                "input-01-Résumé.pdf",
                "input-02-Κεφάλαιο.pdf",
            ]);
    }

    // ---- the zero-selection refusal (RE-1006, absorbed) --------------------------------------

    [Fact]
    public void A_selection_that_prints_nothing_is_exit_3_and_its_report_says_what_was_considered()
    {
        // FS-10 §2's zero-selection paragraph. The selection names only the hidden sheets' EMPTY
        // neighbour — there is none here, so it names the chartsheet-equivalent case instead: a
        // selection of one sheet that paginates to nothing.
        //
        // What separates this from FS-10 OPEN-19's refusal is the sentence, and what they share is
        // the report: sheets[] for every sheet considered, and the parseMs/layoutMs the run actually
        // measured. A refusal taken after LAYOUT is the only refusal in FS-10 §4's exit-3 row with
        // anything to report, and reporting zeroes would be a report claiming a pagination took no
        // time.
        using var output = new DocumentOutput(Prefix);
        using var report = new ReportFile(Prefix);

        var run = CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            Input("PARSE/workbook-sheets"),
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            report.Path,
            "--sheets",
            "Alpha",
        ]);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("the selection printed no sheet", Case.Sensitive);
        run.Diagnostics.ShouldNotContain(
            "no sheet has printable content",
            Case.Sensitive,
            "that is FS-10 OPEN-19's sentence, for a workbook with nothing anywhere to print. A "
            + "user who narrowed a selection to nothing must not be sent to look at their workbook.");

        output.ShouldBeEmpty("FS-10 §4's exit-3 row writes no output.");

        JsonNode json = report.Read();
        json["sheets"]!.AsArray().Count.ShouldBe(
            6,
            "FS-10 §2 makes this refusal's report carry sheets[] for every sheet the run considered.");

        json["timings"]!["parseMs"]!.GetValue<double>().ShouldBeGreaterThan(
            0,
            "the run parsed the workbook before it could know the selection printed nothing.");
        json["timings"]!["layoutMs"]!.GetValue<double>().ShouldBeGreaterThan(
            0,
            "and laid it out — which is exactly what distinguishes this refusal from every other "
            + "exit-3 row, all of which are taken before there is anything to measure.");
        json["timings"]!["renderMs"]!.GetValue<double>().ShouldBe(0, "nothing rendered.");
    }

    [Fact]
    public void A_workbook_with_nothing_to_print_keeps_OPEN_19s_own_sentence()
    {
        // The control for the row above: with no selection stated, the workbook itself is what is
        // empty, and OPEN-19's sentence is the true one. Both refusals are exit 3 and both now carry
        // the same report shape, so the sentence is the only thing that tells them apart — which is
        // what makes this control load-bearing rather than decorative.
        using var output = new DocumentOutput(Prefix);
        using var report = new ReportFile(Prefix);

        var run = CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            Input("PARSE/workbook-sheets"),
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            report.Path,
        ]);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("no sheet has printable content", Case.Sensitive);
        report.Read()["sheets"]!.AsArray().Count.ShouldBe(6);
    }

    // ---- helpers ------------------------------------------------------------------------------

    /// <summary>One <c>convert</c> of a fixture workbook to a single document.</summary>
    private static CliRun Convert(string fixture, DocumentOutput output, params string[] options) =>
        ConvertFile(Input(fixture), output, options);

    /// <summary>The same, for a workbook that is not a committed fixture.</summary>
    /// <param name="input">The workbook's path.</param>
    /// <param name="output">Where the document and the report go.</param>
    /// <param name="options">The options under test.</param>
    /// <returns>The run.</returns>
    private static CliRun ConvertFile(string input, DocumentOutput output, params string[] options) =>
        CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            input,
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            output.ReportPath,
            .. options,
        ]);

    /// <summary>One <c>--split-sheets</c> convert of a fixture workbook into a directory.</summary>
    private static CliRun ConvertInto(
        string fixture,
        PageDirectory directory,
        ReportFile? report,
        params string[] options) =>
        SplitFile(Input(fixture), directory, report, options);

    /// <summary>The same, for a workbook that is not a committed fixture.</summary>
    /// <param name="input">The workbook's path.</param>
    /// <param name="directory">Where the set goes.</param>
    /// <param name="report">Where the one report goes, or <see langword="null"/> to ask for none.</param>
    /// <param name="options">The options under test.</param>
    /// <returns>The run.</returns>
    private static CliRun SplitFile(
        string input,
        PageDirectory directory,
        ReportFile? report,
        params string[] options) =>
        CliRun.Of(
        [
            "sheets",
            CliGrammar.Convert,
            input,
            CliGrammar.ShortOutputOption,
            directory.Path,
            CliGrammar.SplitSheetsOption,
            .. report is null ? Array.Empty<string>() : [CliGrammar.ReportOption, report.Path],
            .. options,
        ]);

    /// <summary>The report of a completed run.</summary>
    private static JsonNode Report(DocumentOutput output) =>
        JsonNode.Parse(File.ReadAllText(output.ReportPath))
            ?? throw new InvalidOperationException("the report is not JSON.");

    /// <summary>FS-10 §7.1's canonical options echo out of a run's report.</summary>
    private static JsonNode Echo(DocumentOutput output) => Report(output)["options"]!;

    /// <summary>How many pages a run's report says it wrote.</summary>
    private static int Pages(DocumentOutput output) =>
        Report(output)["pages"]!["count"]!.GetValue<int>();

    /// <summary>The names of the sheets a run printed, in the report's own order.</summary>
    private static string[] Printed(DocumentOutput output) =>
    [
        .. Report(output)["sheets"]!.AsArray()
            .Where(static sheet => sheet!["printed"]!.GetValue<bool>())
            .Select(static sheet => sheet!["name"]!.GetValue<string>()),
    ];

    /// <summary>The names of the sheets a run's report calls hidden, in the report's own order.</summary>
    private static string[] Hidden(DocumentOutput output) =>
    [
        .. Report(output)["sheets"]!.AsArray()
            .Where(static sheet => sheet!["hidden"]!.GetValue<bool>())
            .Select(static sheet => sheet!["name"]!.GetValue<string>()),
    ];

    /// <summary>One <c>sheets[]</c> row of a run's report, by sheet name.</summary>
    private static JsonNode Row(DocumentOutput output, string sheet) =>
        Report(output)["sheets"]!.AsArray()
            .Single(entry => string.Equals(
                entry!["name"]!.GetValue<string>(),
                sheet,
                StringComparison.Ordinal))!;

    /// <summary>
    /// A PDF's <c>/ID</c> as written in its trailer, as an opaque string for comparison.
    /// </summary>
    /// <param name="path">The document.</param>
    /// <returns>The trailer's <c>/ID</c> array, verbatim.</returns>
    /// <remarks>
    /// Read as text out of the tail of the file rather than through a PDF reader: what this suite
    /// needs is whether four documents carry four different ids, and the hex strings are their own
    /// answer to that. A reader would be a dependency for a string comparison.
    /// </remarks>
    private static string DocumentId(string path)
    {
        string text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path));
        int at = text.LastIndexOf("/ID", StringComparison.Ordinal);
        at.ShouldBeGreaterThan(-1, $"{Path.GetFileName(path)} carries no /ID at all.");

        int close = text.IndexOf(']', at);
        close.ShouldBeGreaterThan(at, $"{Path.GetFileName(path)}'s /ID array is unterminated.");

        return text[at..(close + 1)];
    }

    /// <summary>A fixture's committed workbook.</summary>
    private static string Input(string fixture) =>
        SheetExportFixtureRegeneration.FixtureFile(fixture, "input.xlsx");

    /// <summary>
    /// A generated workbook on disk, in a directory of its own, for the rows no committed fixture
    /// can carry.
    /// </summary>
    /// <remarks>
    /// Exactly one thing needs it — <see cref="SheetExportFixtures.BuildWithDroppedSheetElement"/>'s
    /// schema-invalid package, which cannot be committed because it can carry no observed Excel
    /// verdict — so it is private here rather than beside <see cref="DocumentOutput"/> in the shared
    /// file. Under the OS temp directory for that type's reason: several censuses in this repo read
    /// <c>spec/</c> and <c>src/</c>, and a stray workbook in either reds a test that has nothing to
    /// do with the one that wrote it.
    /// </remarks>
    private sealed class ScratchWorkbook : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory(Prefix).FullName;

        /// <summary>Writes the workbook where a run can be pointed at it.</summary>
        /// <param name="bytes">The package.</param>
        internal ScratchWorkbook(byte[] bytes)
        {
            File.WriteAllBytes(Path, bytes);
        }

        /// <summary>
        /// The workbook's path. The stem is <c>input</c>, like every fixture's, so a name a run
        /// derives from it reads the same as one derived from a fixture.
        /// </summary>
        internal string Path => System.IO.Path.Combine(_directory, "input.xlsx");

        /// <inheritdoc/>
        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }

    /// <summary>
    /// A staging directory of this suite's own, and the host that pipes into it — what row 9 needs to
    /// reach the pipeline's <c>--split-sheets</c> guard.
    /// </summary>
    /// <remarks>
    /// A directory rather than a path, for <c>ScratchOutput</c>'s reason: "the staging file is gone"
    /// is a statement about an empty directory rather than about the one name somebody remembered to
    /// check. Its own and not <c>CliHost</c>'s default, because that one is per-process (FS-10
    /// <b>OPEN-17</b>) and one test host runs every class in this assembly —
    /// <c>CliStdinStdoutFixtureTests</c> carries the same instrument for the same reason and could
    /// not lend it without making one suite's scratch directory the other's.
    /// </remarks>
    private sealed class Staging : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory(Prefix).FullName;

        /// <summary>A host that pipes these bytes in, with the FS-12 §5 defaults in force.</summary>
        /// <param name="bytes">What standard input carries.</param>
        /// <returns>The host.</returns>
        internal CliHost Host(byte[] bytes) => CliRun.Host with
        {
            StandardInput = () => new MemoryStream(bytes, writable: false),
            StdinStagingPath = System.IO.Path.Combine(_directory, "staged" + StdinStaging.NameSuffix),
        };

        /// <summary>Asserts the run left no staging file behind.</summary>
        internal void ShouldBeEmpty() =>
            Directory.EnumerateFileSystemEntries(_directory)
                .Select(System.IO.Path.GetFileName)
                .ShouldBeEmpty(
                    "FS-12 §10.3's top-level finally owns the FS-10 §2 staging file too: a piped run "
                    + "leaves nothing behind, however it ended.");

        /// <inheritdoc/>
        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }
}

/// <summary>
/// A <c>--report</c> destination in the OS temp directory, for the rows that read a report back off
/// disk.
/// </summary>
/// <remarks>
/// Under the temp directory and not in the worktree, for <see cref="DocumentOutput"/>'s reason:
/// several censuses in this repo read <c>spec/</c> and <c>src/</c>, and a stray JSON file in either
/// reds a test that has nothing to do with the one that wrote it.
/// </remarks>
/// <param name="prefix">A temp-directory name prefix identifying the suite.</param>
internal sealed class ReportFile(string prefix) : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory(prefix).FullName;

    /// <summary>Where the run is told to write its FS-09 report.</summary>
    internal string Path => System.IO.Path.Combine(_directory, "report.json");

    /// <summary>The report, parsed.</summary>
    /// <returns>Its root object.</returns>
    internal JsonNode Read() =>
        JsonNode.Parse(File.ReadAllText(Path))
            ?? throw new InvalidOperationException("the report is not JSON.");

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
