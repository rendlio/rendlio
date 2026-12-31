using Rendlio.Tools.ZooSweep;

namespace ZooSweep.Tests;

/// <summary>
/// AT-08..AT-14 — the triage buckets: what the battery calls a conformant refusal, what it calls a
/// defect, and how the two runs of a non-ok file settle whether the answer is deterministic.
/// </summary>
public sealed class OutcomeTests
{
    [Fact]
    public void AT08_A_workbook_that_parses_is_ParseOk_and_the_run_exits_zero()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx");

        SweepRun run = dataset.Sweep();

        run.ExitCode.ShouldBe(0);
        run.Field("a.xlsx", "kind").ShouldBe("ParseOk");
        run.Aggregate.ShouldContain("**None.** No file crashed the guarded parse and none hung it.");
    }

    [Fact]
    public void AT09_A_compound_file_is_a_conformant_refusal_carrying_its_FS_01_code()
    {
        // FS-01 §1.1 rule 2. Both fixtures are OLE2 containers, and refusing them is the contract
        // rather than a fault — so they must not land anywhere near the defect table.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "legacy.xlsx")
            .WithFixture("PARSE/encrypted-cfb", "input.xlsx", "encrypted.xlsx");

        SweepRun run = dataset.Sweep();

        run.ExitCode.ShouldBe(0);
        run.Field("legacy.xlsx", "kind").ShouldBe("Refused");
        run.Field("legacy.xlsx", "code").ShouldBe("W1002");
        run.Field("encrypted.xlsx", "kind").ShouldBe("Refused");
        run.Aggregate.ShouldContain("| `Refused` | 2 |");
    }

    [Fact]
    public void AT10_A_refusal_is_confirmed_by_a_second_run_and_is_not_a_flapper()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "legacy.xlsx");

        SweepRun run = dataset.Sweep();

        run.Field("legacy.xlsx", "rerun_kind").ShouldBe("Refused");
        run.Field("legacy.xlsx", "rerun_code").ShouldBe("W1002");
        run.Field("legacy.xlsx", "flapper").ShouldBe("-");
        run.Aggregate.ShouldContain("**None.** Every non-`ParseOk` file gave the same answer twice.");
    }

    [Fact]
    public void AT11_A_file_that_parses_is_not_run_twice()
    {
        // The confirmation run doubles the cost of the whole sweep if it is not restricted to the
        // outcomes that need confirming, and at 250 000 files that is the difference between an
        // afternoon and a day.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx");

        SweepRun run = dataset.Sweep();

        run.Field("a.xlsx", "rerun_kind").ShouldBe("-");
    }

    [Fact]
    public void AT12_Warning_codes_reach_the_aggregate_split_by_whether_they_ended_the_run()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/sheetdata-unordered", "input.xlsx", "unordered.xlsx")
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "legacy.xlsx");

        SweepRun run = dataset.Sweep();

        // W1030 is FS-01 §3's note about rows out of order: reported, exit 1, but not a terminal
        // guard fault — so it belongs in the non-terminal table and W1002 in the terminal one.
        run.Field("unordered.xlsx", "kind").ShouldBe("ParseOk");
        run.Field("unordered.xlsx", "warnings").ShouldBe("W1030=1");

        string terminal = Section(run, "### 4.1", "### 4.2");
        string nonTerminal = Section(run, "### 4.2", "## 5.");
        terminal.ShouldContain("| `W1002` | 1 |");
        terminal.ShouldNotContain("W1030");
        nonTerminal.ShouldContain("| `W1030` | 1 |");
    }

    [Fact]
    public void AT13_An_unreadable_path_is_recorded_as_environment_rather_than_as_a_defect()
    {
        using var dataset = TestDataset.Empty();
        using var locked = new FileStream(
            Path.Combine(dataset.Root, "locked.xlsx"),
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None);
        locked.Write([0x50, 0x4B, 0x03, 0x04]);
        locked.Flush();

        SweepRun run = dataset.Sweep();

        // An exclusive share on Windows makes File.ReadAllBytes fail; the file is neither a
        // finding about the engine nor something to drop on the floor.
        run.ExitCode.ShouldBe(0);
        run.Field("locked.xlsx", "kind").ShouldBe("Unreadable");
        run.Aggregate.ShouldContain("| `Unreadable` | 1 |");
    }

    [Fact]
    public void AT14_A_crash_signature_names_the_engine_frame_and_carries_no_path_or_line_number()
    {
        // The signature is what the aggregate deduplicates by and what a filed work item is
        // titled with, so it has to be stable across an unrelated edit and safe to commit.
        Exception thrown = Catch();

        string signature = ExceptionSignature.Of(thrown);

        signature.ShouldStartWith("System.InvalidOperationException @ ");
        signature.ShouldContain("ZooSweep.Tests.OutcomeTests.Catch");
        signature.ShouldNotContain(".cs");
        signature.ShouldNotContain(Path.DirectorySeparatorChar);
    }

    [Fact]
    public void AT15_A_signature_reports_the_innermost_exception_not_its_wrapper()
    {
        var wrapped = new InvalidOperationException("outer", Catch());

        ExceptionSignature.Of(wrapped).ShouldStartWith("System.InvalidOperationException @ ");
        ExceptionSignature.Unwrap(wrapped).Message.ShouldBe("boom");
    }

    /// <summary>
    /// Produces a thrown-and-caught exception with a real stack. Its frames are all in
    /// <c>ZooSweep.Tests</c>, which is not an engine namespace — so this also exercises the
    /// fallback: with no <c>Rendlio.*</c> frame to name, the signature takes the outermost frame
    /// and says <c>(no engine frame)</c> rather than pretending to a location it does not have.
    /// </summary>
    private static InvalidOperationException Catch()
    {
        try
        {
            throw new InvalidOperationException("boom");
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }

    private static string Section(SweepRun run, string from, string to)
    {
        int start = run.Aggregate.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"no '{from}' heading:\n{run.Aggregate}");
        int end = run.Aggregate.IndexOf(to, start, StringComparison.Ordinal);
        end.ShouldBeGreaterThanOrEqualTo(0, $"no '{to}' heading after '{from}'");
        return run.Aggregate[start..end];
    }
}
