using Rendlio.Tools.ZooSweep;

namespace ZooSweep.Tests;

/// <summary>
/// AT-32..AT-40 — the command line and the two pieces of run state that survive a process:
/// the detailed map a <c>--resume</c> reads back, and the in-flight marker that is the only way a
/// process-fatal crash reaches the report.
/// </summary>
public sealed class CommandLineTests
{
    /// <summary>A map header this build does not recognise — the schema conflict of AT-42.</summary>
    private const string ForeignHeader = "sha256\tsomething\telse\n";

    [Fact]
    public void AT32_Every_required_option_is_required()
    {
        using var dataset = TestDataset.Empty();

        Reject([], "at least one --root is required.");
        Reject(["--root", dataset.Root], "--dataset is required.");
        Reject(["--root", dataset.Root, "--dataset", "d"], "--out is required.");
        Reject(["--root", dataset.Root, "--dataset", "d", "--out", dataset.Output, "--nope"], "unknown option '--nope'.");
    }

    [Fact]
    public void AT33_A_root_that_is_not_a_directory_is_refused_rather_than_swept_as_empty()
    {
        // Refusing beats an empty report: a mistyped root would otherwise produce an aggregate
        // that says, truthfully and uselessly, that nothing was found.
        string missing = Path.Combine(Path.GetTempPath(), "rendlio-zoosweep-absent-" + Guid.NewGuid().ToString("N"));

        Reject(["--root", missing], $"--root '{missing}' is not a directory.");
    }

    [Fact]
    public void AT34_Numeric_options_must_be_positive_integers()
    {
        using var dataset = TestDataset.Empty();
        string[] required = ["--root", dataset.Root, "--dataset", "d", "--out", dataset.Output];

        Reject([.. required, "--limit", "0"], "--limit needs a positive integer.");
        Reject([.. required, "--limit", "-3"], "--limit needs a positive integer.");
        Reject([.. required, "--timeout-seconds", "x"], "--timeout-seconds needs a positive integer.");
        Reject([.. required, "--max-hangs"], "--max-hangs needs a positive integer.");
    }

    [Fact]
    public void AT35_A_dataset_name_must_be_usable_as_a_filename()
    {
        // It names both output files. A separator here would write the map somewhere the operator
        // did not point at — which, for the artefact that carries dataset paths, is the one
        // mistake worth refusing outright.
        using var dataset = TestDataset.Empty();

        Reject(
            ["--root", dataset.Root, "--dataset", "a" + Path.DirectorySeparatorChar + "b", "--out", dataset.Output],
            "--dataset must be usable as a filename.");
    }

    [Fact]
    public void AT36_The_watchdog_allows_two_governor_budgets_plus_the_grace()
    {
        using var dataset = TestDataset.Empty();
        var options = SweepOptions.TryParse(
            ["--root", dataset.Root, "--dataset", "d", "--out", dataset.Output,
             "--timeout-seconds", "10", "--grace-seconds", "4"],
            out string? error);

        options.ShouldNotBeNull(error);

        // Two, because the parse and the OPEN-9 census each arm their own governor: a file that
        // cooperates fully can spend both budgets and must not be called hung for it.
        options.PerFileTimeout.ShouldBe(TimeSpan.FromSeconds(10));
        options.Watchdog.ShouldBe(TimeSpan.FromSeconds(24));
        options.Limits.Timeout.ShouldBe(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void AT37_Only_the_deadline_moves_off_its_FS_12_default()
    {
        using var dataset = TestDataset.Empty();
        var options = SweepOptions.TryParse(
            ["--root", dataset.Root, "--dataset", "d", "--out", dataset.Output],
            out string? error);

        options.ShouldNotBeNull(error);
        options.Limits.ShouldBe(Rendlio.Ooxml.ResourceLimits.Defaults with { Timeout = options.PerFileTimeout });
    }

    [Fact]
    public void AT38_A_limit_truncates_the_considered_set_in_ordinal_order()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx")
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "b.xlsx")
            .WithFixture("PARSE/encrypted-cfb", "input.xlsx", "c.xlsx");

        SweepRun run = dataset.Sweep("--limit", "2");

        run.Aggregate.ShouldContain("| Files enumerated | 3 |");
        run.Aggregate.ShouldContain("| Files considered (`--limit`) | 2 |");
        run.Rows.Count.ShouldBe(2);
        run.Rows.Any(row => row[^1].EndsWith("c.xlsx", StringComparison.Ordinal))
            .ShouldBeFalse("the third file in ordinal order is past the limit");
    }

    [Fact]
    public void AT39_A_resume_skips_what_the_map_already_records()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx")
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "b.xlsx");

        dataset.Sweep("--limit", "1");
        SweepRun resumed = dataset.Sweep("--resume");

        resumed.Aggregate.ShouldContain("| Skipped as already recorded (`--resume`) | 1 |");

        // One row from the first run, one from the second: the map is appended to, not rewritten,
        // and the resumed aggregate covers both — a report that described only the tail would
        // still carry the dataset's name.
        resumed.Rows.Count.ShouldBe(2);
        resumed.Aggregate.ShouldContain("| Files parsed | 2 |");
        resumed.Aggregate.ShouldContain("| `ParseOk` | 1 |");
        resumed.Aggregate.ShouldContain("| `Refused` | 1 |");
        resumed.Field("a.xlsx", "kind").ShouldBe("ParseOk");
        resumed.Field("b.xlsx", "kind").ShouldBe("Refused");
    }

    [Fact]
    public void AT40_An_in_flight_marker_becomes_a_process_fatal_crash_on_the_next_resume()
    {
        // A stack overflow or an unrecoverable OOM takes the sweep down with the file and cannot be
        // caught in process. The marker is written before each parse and deleted after it, so a
        // resume that finds one knows exactly which file was fatal — and reports it rather than
        // silently sweeping past the most severe thing the run could have found.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx");
        var options = SweepOptions.TryParse(
            ["--root", dataset.Root, "--dataset", "test", "--out", dataset.Output, "--resume"],
            out string? error);
        options.ShouldNotBeNull(error);

        Directory.CreateDirectory(options.OutputDirectory);
        File.WriteAllText(options.InFlightMarkerPath, Path.Combine(dataset.Root, "a.xlsx"));

        SweepRun run = dataset.Sweep("--resume");

        run.ExitCode.ShouldBe(1);
        run.Field("a.xlsx", "kind").ShouldBe("Crash");
        run.Field("a.xlsx", "signature").ShouldBe("(process-fatal) @ (no managed frames)");
        run.Aggregate.ShouldContain("`(process-fatal) @ (no managed frames)`");
        File.Exists(options.InFlightMarkerPath).ShouldBeFalse("the marker is cleared once reported");
    }

    [Fact]
    public void AT41_The_marker_does_not_survive_a_clean_run()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx");
        var options = SweepOptions.TryParse(
            ["--root", dataset.Root, "--dataset", "test", "--out", dataset.Output],
            out string? error);
        options.ShouldNotBeNull(error);

        dataset.Sweep();

        File.Exists(options.InFlightMarkerPath).ShouldBeFalse();
    }

    [Fact]
    public void AT42_A_resume_onto_a_map_with_other_columns_is_refused_rather_than_appended_to()
    {
        // The map is the artefact that carries the dataset paths. Appending this build's rows
        // under an earlier build's header would leave one file holding two schemas, and the
        // operator would have to take it apart by hand. Refusing costs one full re-sweep.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx");
        var options = SweepOptions.TryParse(
            ["--root", dataset.Root, "--dataset", "test", "--out", dataset.Output],
            out string? error);
        options.ShouldNotBeNull(error);

        Directory.CreateDirectory(options.OutputDirectory);
        File.WriteAllText(options.DetailedMapPath, ForeignHeader);

        SweepRun run = dataset.Sweep("--resume");

        run.ExitCode.ShouldBe(2);
        run.Stdout.ShouldContain("cannot resume");
        File.ReadAllText(options.DetailedMapPath).ShouldBe(ForeignHeader);
    }

    private static void Reject(string[] args, string expected)
    {
        SweepOptions.TryParse(args, out string? error).ShouldBeNull();
        error.ShouldBe(expected);
    }
}
