using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.7's rules one at a time, and FS-12 §5's merged-range cap (W8104) at its call site —
/// the cases <c>spec/fixtures/PARSE/merged-overlap</c> cannot hold because they need a lowered
/// limit or markup a workbook fixture should not be built out of.
/// </summary>
public sealed class MergedCellsReaderTests
{
    [Fact]
    public void A_merge_past_the_cap_is_W8104_at_exit_4()
    {
        // FS-12 §5's "Merged ranges | RENDLIO_MAX_MERGED_RANGES | 100,000 | W8104, exit 4", at the
        // stage §7's table names ("Sheet parse"). Tested with a lowered cap rather than 100,001
        // real merges: the cap comes from the run's registry, so two is the same code path as a
        // hundred thousand and the assertion does not cost a 4 MiB package.
        WorksheetRunResult run = Run(Merges("A1:A1", "B1:B1", "C1:C1"), Capped(2));

        run.FaultCode.ShouldBe(SecurityWarnings.MergedRangesExceeded);
        run.Status.ShouldBe(ReportStatus.ResourceLimit);
        run.ExitCode.ShouldBe(4);

        ReportWarning warning = run.Warning(SecurityWarnings.MergedRangesExceeded);
        warning.Severity.ShouldBe(WarningSeverity.Error);

        // FS-12 §10.4: the message names the cap and the variable that tunes it, so an operator can
        // act on it. {0} is the cap, not the count.
        warning.Message.ShouldBe("Merged range count exceeds 2 (RENDLIO_MAX_MERGED_RANGES)");
    }

    [Fact]
    public void A_sheet_exactly_at_the_cap_is_accepted()
    {
        // The boundary in the direction that matters: the cap is a maximum, not a strict bound, so
        // a file at it converts. An off-by-one here would refuse legitimate workbooks.
        WorksheetRunResult run = Run(Merges("A1:A1", "B1:B1"), Capped(2));

        run.Fault.ShouldBeNull();
        run.Only.Sheet.Merges.Count.ShouldBe(2);
    }

    [Fact]
    public void The_cap_counts_declared_elements_and_not_accepted_ranges()
    {
        // Every mergeCell cost the parse that found it, whatever became of it — which is why the
        // tally is of declarations. Two of these three overlap and would be dropped, so a reader
        // counting the accepted list would let a file declare any number of overlapping merges past
        // the cap, which is exactly threat T8's shape.
        Run(Merges("A1:B2", "A1:B2", "A1:B2"), Capped(2))
            .FaultCode.ShouldBe(SecurityWarnings.MergedRangesExceeded);
    }

    [Fact]
    public void The_cap_is_refused_before_the_ranges_behind_it_are_built()
    {
        // The count is tested as it grows rather than after the element, so the model never holds
        // the ranges a refused file asked for. The observable is that no sheet came back at all.
        WorksheetRunResult run = Run(Merges("A1:A1", "B1:B1", "C1:C1"), Capped(2));

        run.Contents.ShouldBeEmpty();
        run.Workbook.ShouldNotBeNull().Sheets.ShouldAllBe(sheet => sheet.Merges.Count == 0);
    }

    [Fact]
    public void An_overlap_with_a_merge_that_was_itself_dropped_is_accepted()
    {
        // §4.7 says "overlapping a previously *accepted* merge", so a dropped one leaves nothing
        // behind to collide with. B2:C3 loses to A1:B2; C3:D4 then meets only A1:B2, which it does
        // not touch, so it stands.
        WorksheetRunResult run = Run(Merges("A1:B2", "B2:C3", "C3:D4"));

        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(["A1:B2", "C3:D4"]);
        run.Count(ParseWarnings.OverlappingMergedRange).ShouldBe(1);
    }

    [Fact]
    public void A_range_written_from_its_far_corner_is_ordered()
    {
        // "B2:A1" names the same block as "A1:B2". Ordering here rather than at every consumer is
        // the contract §4.6's areas already carry (DefinedNameGrammar).
        Run(Merges("B2:A1")).Only.Sheet.Merges
            .ShouldBe([new CellRange(new CellRef(1, 1), new CellRef(2, 2))]);

        // And the ordering is not cosmetic: the overlap test has to see it, or a reversed range
        // would collide with nothing.
        Run(Merges("B2:A1", "A1:A1")).Count(ParseWarnings.OverlappingMergedRange).ShouldBe(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("oops")]
    [InlineData("A1:B2:C3")]
    [InlineData("1:3")]
    [InlineData("A:C")]
    [InlineData("AAAA1:AAAB2")]
    [InlineData("A0:B0")]
    [InlineData("$A$1:$B$2 ")]
    public void A_ref_that_names_no_rectangle_is_dropped_and_recorded(string reference)
    {
        // §4.7 states no rule for a @ref that names no rectangle and FS-01 offers no warning code
        // for schema-invalid markup, so the drop is a `skipped` occurrence and the occurrence is
        // the whole entry (OPEN-25 (a)) — the reading §3 already uses for a col span outside the
        // grid. A row range ("1:3") and a column range ("A:C") are not ST_Ref even though §4.6's
        // grammar admits both shapes for a defined name; four column letters name no column, so
        // §4.7's clip does not repair them into XFD; and the trailing space is not whitespace the
        // grammar admits.
        WorksheetRunResult run = Run(Merges(reference));

        run.Only.Sheet.Merges.ShouldBeEmpty();
        run.Feature(Features.F_PARSE_MergedCells, FeatureStatus.Skipped)
            .Detail.ShouldBe(MergedCellsReader.NotARangeDetail);
        run.Has(ParseWarnings.OverlappingMergedRange).ShouldBeFalse();
    }

    [Fact]
    public void A_mergeCell_with_no_ref_is_dropped_and_recorded()
    {
        // The attribute is required by the schema; an element without it names nothing at all,
        // which is the same outcome as one whose @ref does not parse.
        WorksheetRunResult run = Run("<mergeCells count=\"1\"><mergeCell/></mergeCells>");

        run.Only.Sheet.Merges.ShouldBeEmpty();
        run.Feature(Features.F_PARSE_MergedCells, FeatureStatus.Skipped).Count.ShouldBe(1);
    }

    [Fact]
    public void A_mergeCell_written_inside_foreign_markup_is_not_claimed()
    {
        // §2.3: content in a namespace this module does not read is ignored, and ignoring an
        // element is not stepping over it and reading its children (OPEN-23 (f)). A mergeCell one
        // level inside an mc:Ignorable wrapper is placed no more legitimately than one written
        // outside `mergeCells` altogether.
        WorksheetRunResult run = Run(
            """<mergeCells count="1"><foo:ext><mergeCell ref="A1:B2"/></foo:ext></mergeCells>""");

        run.Only.Sheet.Merges.ShouldBeEmpty();
        run.Features.ShouldNotContain(entry =>
            string.Equals(entry.Id, Features.F_PARSE_MergedCells, StringComparison.Ordinal));
    }

    [Fact]
    public void An_empty_mergeCells_element_leaves_the_list_empty_and_says_nothing()
    {
        WorksheetRunResult run = Run("""<mergeCells count="0"/>""");

        run.Only.Sheet.Merges.ShouldBeEmpty();
        run.Warnings.ShouldBeEmpty();
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Two_mergeCells_elements_accumulate_and_still_see_each_other()
    {
        // The schema admits one `mergeCells` per sheet. A file that writes two is schema-invalid and
        // FS-01 states no rule, so the ranges accumulate — nothing in the second contradicts the
        // first — and the overlap rule keeps working across the boundary, which is the property that
        // would break if each element got its own accepted set.
        WorksheetRunResult run = Run(Merges("A1:B2") + Merges("B2:C3", "D4:E5"));

        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(["A1:B2", "D4:E5"]);
        run.Count(ParseWarnings.OverlappingMergedRange).ShouldBe(1);
    }

    [Fact]
    public void A_merge_taller_than_the_overlap_index_window_is_still_tested()
    {
        // The overlap check indexes accepted ranges by row band and falls back to a full scan for a
        // range too tall to index. Both sides of that branch have to give the same answer, so this
        // pins the tall path: a full-height merge in column A, then a second one overlapping it,
        // then one in column B that overlaps neither.
        WorksheetRunResult run = Run(Merges("A1:A1048576", "A500:A600", "B1:B1048576"));

        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(["A1:A1048576", "B1:B1048576"]);
        run.Count(ParseWarnings.OverlappingMergedRange).ShouldBe(1);
    }

    [Fact]
    public void A_short_merge_is_tested_against_a_tall_one_and_the_other_way_round()
    {
        // The asymmetric pair the band index makes possible: a one-row merge indexed in one bucket
        // and a full-height merge held outside the index, in both orders. Whichever arrives second
        // has to find the first.
        Run(Merges("A1:A1048576", "A700:B700")).Count(ParseWarnings.OverlappingMergedRange).ShouldBe(1);
        Run(Merges("A700:B700", "A1:A1048576")).Count(ParseWarnings.OverlappingMergedRange).ShouldBe(1);
    }

    [Fact]
    public void A_ref_wholly_outside_the_grid_saturates_onto_the_edge_rather_than_dropping()
    {
        // §4.7's clip has nothing to trim on an axis where *both* corners are past the edge:
        // `A1048600:B1048700` names no row any workbook holds, and saturating collapses it onto the
        // last row as `A1048576:B1048576` — a range no part of the file names. Implemented as
        // saturation because that is what "merges are clipped to sheet limits" says literally; the
        // alternative (dropping a range with no cell inside the grid, the way an unparseable @ref is
        // dropped) is equally available to a later reader, so the reading is filed as FS-01
        // OPEN-25 (e) rather than assumed.
        A1Text.Ranges(Run(Merges("A1048600:B1048700")).Only.Sheet.Merges)
            .ShouldBe(["A1048576:B1048576"]);
    }

    [Fact]
    public void A_saturated_ref_can_displace_a_legitimate_merge_on_the_last_row()
    {
        // The consequence of the reading above, pinned so it is a decision rather than a surprise:
        // the invented one-cell range takes part in the overlap race, so a real merge on row
        // 1 048 576 arriving after it loses. Nothing is lost *silently* — the drop is W1020 plus an
        // approximated occurrence, which is why OPEN-25 (e) is a documented reading and not a
        // defect — but the order decides which of the two survives, so both orders are asserted.
        // Both orders leave the same one accepted *range* — the two refs saturate onto it — so what
        // the assertion has to separate is which @ref the file lost, and the warning quotes that.
        WorksheetRunResult invented = Run(Merges("A1048600:B1048700", "A1048576:B1048576"));

        A1Text.Ranges(invented.Only.Sheet.Merges).ShouldBe(["A1048576:B1048576"]);
        invented.Warning(ParseWarnings.OverlappingMergedRange)
            .Message.ShouldBe("Overlapping merged range A1048576:B1048576 dropped.");

        // The other order: the merge the file really names is accepted, and the wholly-outside one
        // is the one dropped.
        WorksheetRunResult real = Run(Merges("A1048576:B1048576", "A1048600:B1048700"));

        A1Text.Ranges(real.Only.Sheet.Merges).ShouldBe(["A1048576:B1048576"]);
        real.Warning(ParseWarnings.OverlappingMergedRange)
            .Message.ShouldBe("Overlapping merged range A1048600:B1048700 dropped.");
    }

    [Fact]
    public void Merges_are_read_whether_or_not_the_count_attribute_agrees()
    {
        // §3's answer for sharedStrings — "@count/@uniqueCount attributes ignored, actual count
        // used" — applied to mergeCells, which §4.7 does not restate (OPEN-25 (c)). A file whose
        // @count lies must neither truncate nor pad.
        A1Text.Ranges(Run("""<mergeCells count="99"><mergeCell ref="A1:B2"/><mergeCell ref="C1:D2"/></mergeCells>""").Only.Sheet.Merges)
            .ShouldBe(["A1:B2", "C1:D2"]);
    }

    private static ResourceLimits Capped(int merges) =>
        ResourceLimits.Defaults with { MaxMergedRanges = merges };

    private static WorksheetRunResult Run(string worksheetBody, ResourceLimits? limits = null) =>
        WorksheetRun.Build(
            TestPackage.WithWorksheetBody("<sheetData/>" + worksheetBody),
            limits);

    private static string Merges(params string[] references)
    {
        var xml = new StringBuilder();
        xml.Append(CultureInfo.InvariantCulture, $"""<mergeCells count="{references.Length}">""");
        foreach (string reference in references)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{reference}"/>""");
        }

        return xml.Append("</mergeCells>").ToString();
    }

}
