namespace ZooSweep.Tests;

/// <summary>
/// AT-44..AT-45 — the counters as a <em>population</em> quantity rather than a per-file one.
/// </summary>
/// <remarks>
/// <para>AT-16..AT-24 calibrate the scanner against one sheet at a time, which is all the
/// committed fixtures carry. What FS-01 OPEN-9 now states is a sum over 25 551 sheets in 7 434
/// workbooks, and the two ways that sum could be wrong are invisible to a one-sheet test: a
/// census that reached only the first worksheet part of each file, and a resume that lost the
/// counters it restored from the map. Both would report **fewer** out-of-order rows than the
/// population holds, and the number OPEN-9 was settled on is zero — so a false zero is
/// indistinguishable from the finding unless something pins the sum itself.</para>
/// </remarks>
public sealed class PopulationTests
{
    /// <summary>Ordered rows, ordered cells. Contributes to the totals and to nothing else.</summary>
    private const string Clean =
        """<row r="1"><c r="A1"><v>1</v></c><c r="B1"><v>2</v></c></row><row r="2"><c r="A2"><v>3</v></c></row>""";

    /// <summary>Rows 3, 1, 2 — the shape of <c>PARSE/sheetdata-unordered/input.xlsx</c>. One row is lower than its predecessor.</summary>
    private const string RowsUnordered = """<row r="3"/><row r="1"/><row r="2"/>""";

    /// <summary>Both shapes at once: B2 before A2 inside the row, and row 1 after row 2.</summary>
    private const string BothUnordered =
        """<row r="2"><c r="B2"><v>4</v></c><c r="A2"><v>5</v></c></row><row r="1"/>""";

    [Fact]
    public void AT44_The_census_reaches_every_worksheet_and_sums_across_them()
    {
        // Sheet 1 is clean, sheets 2 and 3 are not. A census that scanned only the first
        // worksheet part — or that stopped at the first sheet it found something in — reports
        // zero out-of-order rows here, which is exactly the answer the population gave and
        // exactly the answer FS-01 OPEN-9 was closed on. This is the test that tells the two
        // apart.
        using TestDataset dataset = TestDataset.Empty()
            .WithWorkbook("three-sheets.xlsx", Clean, RowsUnordered, BothUnordered);

        SweepRun run = dataset.Sweep();

        run.Field("three-sheets.xlsx", "kind").ShouldBe("ParseOk");
        run.Field("three-sheets.xlsx", "sheets").ShouldBe("3");

        // 2 + 3 + 2 rows and 3 + 0 + 2 cells: every sheet was read, not just the first.
        run.Field("three-sheets.xlsx", "rows").ShouldBe("7");
        run.Field("three-sheets.xlsx", "cells").ShouldBe("5");

        // One out-of-order row in sheet 2 and one in sheet 3 — a sum, not a flag.
        run.Field("three-sheets.xlsx", "rows_ooo").ShouldBe("2");
        run.Field("three-sheets.xlsx", "cells_ooo").ShouldBe("1");

        // Nothing leaks into the neighbouring buckets that would let a miscount hide.
        run.Field("three-sheets.xlsx", "rows_no_r").ShouldBe("0");
        run.Field("three-sheets.xlsx", "cells_no_r").ShouldBe("0");
        run.Field("three-sheets.xlsx", "rows_dup").ShouldBe("0");
        run.Field("three-sheets.xlsx", "cells_dup").ShouldBe("0");
        run.Field("three-sheets.xlsx", "unusable").ShouldBe("0");

        // §8's Sheets column is the per-sheet sum, so it has to say 2 of 3 sheets and not 1 file.
        run.Aggregate.ShouldContain("| Scanned | 1 | 3 |");
        run.Aggregate.ShouldContain("| With an out-of-order `row/@r` | 1 | 2 |");
        run.Aggregate.ShouldContain("| With an out-of-order `c/@r` in a row | 1 | 1 |");
        run.Aggregate.ShouldContain("| `row` | 7 | 0 | 2 | 0 |");
        run.Aggregate.ShouldContain("| `c` | 5 | 0 | 1 | 0 |");
    }

    [Fact]
    public void AT45_A_resume_restores_the_OPEN_9_counters_exactly()
    {
        // The README hands the operator `--resume` for the 250 000-file FUSE run, so most of a
        // full population's counters can reach the aggregate through the map rather than from a
        // live parse. Anything the round-trip drops is subtracted from a number the FS quotes.
        using TestDataset dataset = TestDataset.Empty()
            .WithWorkbook("a-three-sheets.xlsx", Clean, RowsUnordered, BothUnordered)
            // Refused, so it adds files to the run and nothing to the census: whatever moves
            // between the two aggregates below moved because of the resume.
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "b-refused.xlsx");

        SweepRun live = dataset.Sweep("--limit", "1");
        SweepRun resumed = dataset.Sweep("--resume");

        resumed.Aggregate.ShouldContain("| Skipped as already recorded (`--resume`) | 1 |");
        resumed.Field("a-three-sheets.xlsx", "kind").ShouldBe("ParseOk");
        resumed.Field("b-refused.xlsx", "kind").ShouldBe("Refused");

        // The element counters are the ones OPEN-9 quotes, and they survive the map exactly.
        live.Aggregate.ShouldContain("| `row` | 7 | 0 | 2 | 0 |");
        live.Aggregate.ShouldContain("| `c` | 5 | 0 | 1 | 0 |");
        resumed.Aggregate.ShouldContain("| `row` | 7 | 0 | 2 | 0 |");
        resumed.Aggregate.ShouldContain("| `c` | 5 | 0 | 1 | 0 |");

        // The file column survives too: the workbook is still counted as one file holding an
        // out-of-order row, which is the quantity §8's first table leads with.
        live.Aggregate.ShouldContain("| With an out-of-order `row/@r` | 1 | 2 |");
        resumed.Aggregate.ShouldContain("| With an out-of-order `row/@r` | 1 | 1 |");

        // ...and the Sheets column does not, by design: one map row is one file, so the four
        // per-sheet flags come back as a floor of 1. AggregateReport documents that in a callout
        // whenever anything was restored, and this is the assertion that keeps the callout true —
        // 2 became 1 above, and a reader who did not see the warning would read it as a fall.
        resumed.Aggregate.ShouldContain("restored from the detailed\n> map by `--resume` rather than re-parsed");
        resumed.Aggregate.ShouldContain("their contribution to the *Sheets* column is a floor");
    }
}
