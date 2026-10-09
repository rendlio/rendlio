using System.Globalization;
using System.Text;
using System.Xml;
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
    /// <summary>
    /// Rows a range has to span before <see cref="MergedCellsReader"/> stops indexing it — its
    /// <c>IndexBandRows</c> × <c>IndexMaxBands</c>. Restated rather than read off the reader
    /// because both are private, and because the subject of the test that uses it is precisely
    /// that the two sides of the threshold agree.
    /// </summary>
    private const int UnindexedRowSpan = 64 * 16;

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
        // the whole entry (OPEN-34 (a)) — the reading §3 already uses for a col span outside the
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
        // OPEN-34 (e) rather than assumed.
        A1Text.Ranges(Run(Merges("A1048600:B1048700")).Only.Sheet.Merges)
            .ShouldBe(["A1048576:B1048576"]);
    }

    [Fact]
    public void A_saturated_ref_can_displace_a_legitimate_merge_on_the_last_row()
    {
        // The consequence of the reading above, pinned so it is a decision rather than a surprise:
        // the invented one-cell range takes part in the overlap race, so a real merge on row
        // 1 048 576 arriving after it loses. Nothing is lost *silently* — the drop is W1020 plus an
        // approximated occurrence, which is why OPEN-34 (e) is a documented reading and not a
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
        // used" — applied to mergeCells, which §4.7 does not restate (OPEN-34 (c)). A file whose
        // @count lies must neither truncate nor pad.
        A1Text.Ranges(Run("""<mergeCells count="99"><mergeCell ref="A1:B2"/><mergeCell ref="C1:D2"/></mergeCells>""").Only.Sheet.Merges)
            .ShouldBe(["A1:B2", "C1:D2"]);
    }

    [Fact]
    public void The_cap_is_spent_per_sheet_rather_than_across_the_workbook()
    {
        // FS-01 OPEN-35's reading, and the only place it is observable. FS-12 §5's row states no
        // scope for W8104 — the neighbouring row spells out "(workbook total)" and this one does
        // not — so it is read per sheet, matching the "Sheet parse" its own stage column names.
        // The consequence is that a workbook of n sheets may declare n times the cap, which the
        // OPEN row states rather than hides. Pinned here so that whichever way the FS owner
        // settles it, the change arrives as a test diff and not as a silently different verdict.
        WorksheetRunResult run = RunSheets(
            Capped(2),
            Merges("A1:A1", "B1:B1"),
            Merges("A1:A1", "B1:B1"));

        run.Fault.ShouldBeNull();
        run.ExitCode.ShouldBe(0);
        run.Contents.Select(static content => content.Sheet.Merges.Count).ShouldBe([2, 2]);
    }

    [Fact]
    public void One_sheet_past_the_cap_ends_the_conversion_whatever_the_sheets_before_it_declared()
    {
        // Per sheet is a scope, not a leniency: the cap is still a hard fault (FS-12 §5, exit 4),
        // so the sheet that trips it ends the run rather than being dropped from an otherwise
        // successful workbook — and the merges of the sheets already read never reach the model.
        WorksheetRunResult run = RunSheets(
            Capped(2),
            Merges("A1:A1"),
            Merges("A1:A1", "B1:B1", "C1:C1"));

        run.FaultCode.ShouldBe(SecurityWarnings.MergedRangesExceeded);
        run.ExitCode.ShouldBe(4);
        run.Only.Sheet.Merges.Count.ShouldBe(1);
        run.Workbook.ShouldNotBeNull().Sheets.ShouldAllBe(sheet => sheet.Merges.Count == 0);
    }

    [Fact]
    public void A_mergeCell_nested_inside_another_is_consumed_with_it_and_never_becomes_a_merge()
    {
        // The other half of OPEN-23 (f), in the one shape the namespace check cannot catch: both
        // elements are SpreadsheetML and share a name, so only XmlChildren.Each's depth rule and
        // its consume-the-child step keep the inner one from arriving as a merge of the sheet's
        // own. `A_mergeCell_written_inside_foreign_markup_is_not_claimed` covers the foreign
        // wrapper; this covers the native one.
        WorksheetRunResult run = Run(
            """<mergeCells count="1"><mergeCell ref="A1:B2"><mergeCell ref="D1:E2"/></mergeCell></mergeCells>""");

        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(["A1:B2"]);
    }

    [Fact]
    public void The_merge_loop_observes_a_host_cancellation_on_the_entry_cadence()
    {
        // FS-12 §9 at the one loop in this reader that can run long: §5 admits a hundred thousand
        // merges and a file may declare them all as a single element, so without a checkpoint
        // inside the loop the pass would not look at the host's token until the part ended.
        //
        // Driven against the reader directly rather than through a package, because the streamed
        // pass takes an end-of-part checkpoint of its own and a whole-package test would stay green
        // with this cadence deleted. The pair is what isolates it: one element short of the
        // interval must not throw, and one element at it must.
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        ReadDirectly(ResourceGovernor.EntryCheckpointInterval - 1, cancellation.Token);
        Should.Throw<OperationCanceledException>(
            () => ReadDirectly(ResourceGovernor.EntryCheckpointInterval, cancellation.Token));
    }

    [Fact]
    public void The_overlap_rule_agrees_with_a_naive_scan_over_a_generated_sheet()
    {
        // The overlap test is the one part of §4.7 that is not a transcription of the rule: an
        // index by row band, with a full scan for a range too tall to index and a second one for a
        // query that tall. The cases above pin the branches that were thought of; this pins the
        // rule itself over a sheet built to cross the index's window in every combination — the
        // accepted set has to be exactly the one a reader comparing every candidate against every
        // range already accepted would produce, whatever the index does underneath. What it does
        // not re-derive is the intersection formula, which the hand-picked cases already own; the
        // subject here is which ranges the index lets that formula see.
        List<CellRange> candidates = GeneratedRanges();
        List<CellRange> expected = NaivelyAccepted(candidates);

        WorksheetRunResult run = Run(Merges([.. candidates.Select(A1Text.Range)]));

        A1Text.Ranges(run.Only.Sheet.Merges).ShouldBe(A1Text.Ranges(expected));
        run.Count(ParseWarnings.OverlappingMergedRange).ShouldBe(candidates.Count - expected.Count);

        // And the generated sheet really reaches both sides of the branch and really makes the rule
        // bite. Without these the assertion above stays true and says nothing, which is not
        // hypothetical: the first draft of this generator took the recurrence's low bits and
        // produced no tall range at all, and only this line noticed.
        int tallCandidates = candidates.Count(range => Rows(range) > UnindexedRowSpan);
        int tallAccepted = expected.Count(range => Rows(range) > UnindexedRowSpan);

        tallAccepted.ShouldBeGreaterThan(0);                 // ranges land outside the index
        tallCandidates.ShouldBeGreaterThan(tallAccepted);    // and a query that tall finds one there
        expected.ShouldContain(range => Rows(range) <= UnindexedRowSpan);
        expected.Count.ShouldBeLessThan(candidates.Count);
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

    private static WorksheetRunResult RunSheets(ResourceLimits limits, params string[] worksheetBodies) =>
        WorksheetRun.Build(
            TestPackage.WithWorksheetBodies([.. worksheetBodies.Select(static body => "<sheetData/>" + body)]),
            limits);

    /// <summary>
    /// Feeds one <c>mergeCells</c> element of <paramref name="merges"/> single-cell children
    /// straight to the reader, outside a package, so that a checkpoint taken during the call can
    /// only be this reader's.
    /// </summary>
    /// <param name="merges">How many <c>mergeCell</c> children to write.</param>
    /// <param name="token">The host token the governor carries.</param>
    private static void ReadDirectly(int merges, CancellationToken token)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<mergeCells xmlns="{OoxmlNamespaces.SpreadsheetMl}" count="{merges}">""");
        for (int row = 1; row <= merges; row++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="A{row}"/>""");
        }

        xml.Append("</mergeCells>");

        using var content = new StringReader(xml.ToString());
        using var reader = XmlReader.Create(content);
        _ = reader.MoveToContent();

        using var governor = new ResourceGovernor(ResourceLimits.Defaults, token);
        new MergedCellsReader(new ReportBuilder(GuardedRun.Messages), "Sheet1", governor).Read(reader);
    }

    private static int Rows(CellRange range) => range.To.Row1 - range.From.Row1 + 1;

    /// <summary>
    /// A sheet's worth of merge candidates from an explicit recurrence — a linear congruential
    /// generator with Numerical Recipes' constants — rather than from <see cref="Random"/>, whose
    /// seeded sequence is a promise of the BCL and not of this file. Heights straddle the index's
    /// window, and the 400 candidates are packed into 32 columns of 5 000 rows so that collisions
    /// are the common case rather than the rare one; nothing comes near the grid's edge, so §4.7's
    /// clip stays out of the comparison.
    /// </summary>
    /// <returns>The candidates, in the document order the file will state them in.</returns>
    private static List<CellRange> GeneratedRanges()
    {
        int[] heights = [1, 1, 1, 2, 3, 8, 200, 2_000];
        var ranges = new List<CellRange>();
        uint state = 20_260_822;

        for (int index = 0; index < 400; index++)
        {
            int row = 1 + (int)(Next(ref state) % 5_000);
            int height = heights[(int)(Next(ref state) % (uint)heights.Length)];
            int column = 1 + (int)(Next(ref state) % 32);
            int width = 1 + (int)(Next(ref state) % 3);
            ranges.Add(new CellRange(
                new CellRef(row, column),
                new CellRef(row + height - 1, column + width - 1)));
        }

        return ranges;
    }

    /// <summary>
    /// The next draw: the recurrence advanced, and its <b>high</b> half returned.
    /// </summary>
    /// <param name="state">The generator's state, advanced in place.</param>
    /// <returns>Bits 16..31 of the new state.</returns>
    /// <remarks>
    /// The shift is load-bearing. Bit <c>k</c> of a power-of-two-modulus LCG has period at most
    /// <c>2^(k+1)</c>, so the low three bits repeat every eight draws — and with four draws per
    /// candidate, a height taken from <c>state % 8</c> alternates between two of the eight
    /// entries and never reaches the tall one. That is what the first draft of this generator did,
    /// and what the "reaches both sides of the branch" assertions exist to catch.
    /// </remarks>
    private static uint Next(ref uint state) =>
        (state = unchecked((state * 1_664_525) + 1_013_904_223)) >> 16;

    /// <summary>
    /// §4.7's rule with no index behind it: a candidate is accepted when it intersects none of the
    /// ranges accepted before it.
    /// </summary>
    /// <param name="candidates">The candidates, in document order.</param>
    /// <returns>What survives, in the same order.</returns>
    private static List<CellRange> NaivelyAccepted(IReadOnlyList<CellRange> candidates)
    {
        var accepted = new List<CellRange>();
        foreach (CellRange candidate in candidates)
        {
            if (!accepted.Any(range => Intersects(range, candidate)))
            {
                accepted.Add(candidate);
            }
        }

        return accepted;
    }

    private static bool Intersects(CellRange a, CellRange b) =>
        a.From.Row1 <= b.To.Row1
        && b.From.Row1 <= a.To.Row1
        && a.From.Col1 <= b.To.Col1
        && b.From.Col1 <= a.To.Col1;
}
