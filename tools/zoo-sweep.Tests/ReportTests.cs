using System.Text.RegularExpressions;

namespace ZooSweep.Tests;

/// <summary>
/// AT-25..AT-31 — the split between the two artefacts. The aggregate is committed and the map is
/// not, so everything that could identify a third-party file has to be on one side of that line
/// and nothing may cross it.
/// </summary>
public sealed partial class ReportTests
{
    [Fact]
    public void AT25_The_aggregate_names_no_dataset_file_and_no_path()
    {
        // POI's own corpus holds names like `0-www-crossref-org.lib.rivier.edu_….xlsm`, and a
        // FUSE GUID resolves back to a crawled URL. Neither may reach a committed document.
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "0-www-example-org.person-name.xlsx")
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "second-identifiable-name.xlsx");

        SweepRun run = dataset.Sweep();

        run.Aggregate.ShouldNotContain("0-www-example-org");
        run.Aggregate.ShouldNotContain("second-identifiable-name");
        run.Aggregate.ShouldNotContain(dataset.Root);
        run.Aggregate.ShouldNotContain(dataset.Output);
        run.Aggregate.ShouldNotContain(Path.GetTempPath());

        // The extension tally does print `.xlsx`, and should: a count of extensions is not a list
        // of filenames. What must never appear is a name, and these two were chosen to look like
        // the ones the real datasets carry.
        run.Aggregate.ShouldContain("| `.xlsx` | 2 |");

        // …and the map, which is the thing that stays local, does carry them.
        run.Map.ShouldContain("0-www-example-org");
        run.Map.ShouldContain(dataset.Root);
    }

    [Fact]
    public void AT26_The_aggregate_names_no_machine_or_user()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx");

        SweepRun run = dataset.Sweep();

        run.Aggregate.ShouldNotContain(Environment.MachineName);
        run.Aggregate.ShouldNotContain(Environment.UserName);
        run.Aggregate.ShouldContain("| Host | ");
    }

    [Fact]
    public void AT27_Every_file_the_aggregate_identifies_is_a_prefix_of_a_hash_in_the_map()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx")
            .WithFixture("PARSE/detect-only-parts", "input.xlsx", "b.xlsx");

        SweepRun run = dataset.Sweep();

        string[] hashes = [.. run.Rows.Select(row => row[0])];
        IReadOnlyList<string> identifiers =
            [.. ShortId().Matches(run.Aggregate).Select(match => match.Groups[1].Value)];

        identifiers.ShouldNotBeEmpty("the slowest-files table should name the files it timed");
        foreach (string identifier in identifiers)
        {
            hashes.ShouldContain(
                hash => hash.StartsWith(identifier, StringComparison.Ordinal),
                $"'{identifier}' is in the aggregate but is no file's hash prefix");
        }
    }

    [Fact]
    public void AT28_Two_runs_over_the_same_dataset_agree_everywhere_but_the_timings()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx")
            .WithFixture("PARSE/sheetdata-unordered", "input.xlsx", "b.xlsx")
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "c.xlsx");

        string first = dataset.Sweep().Aggregate;
        string second = dataset.Sweep().Aggregate;

        // §7 is a measurement of the host and says so. Everything else is a function of the bytes,
        // and a difference there means the tool has state it should not have.
        Timeless(first).ShouldBe(Timeless(second));
    }

    [Fact]
    public void AT29_The_outcome_histogram_totals_the_files_that_were_parsed()
    {
        using TestDataset dataset = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx")
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "b.xlsx")
            .WithFixture("PARSE/encrypted-cfb", "input.xlsx", "c.xlsx");

        SweepRun run = dataset.Sweep();

        run.Aggregate.ShouldContain("| Files parsed | 3 |");
        run.Aggregate.ShouldContain("| **total** | 3 | | |");
        run.Rows.Count.ShouldBe(3);
    }

    [Fact]
    public void AT30_An_empty_dataset_produces_a_report_rather_than_an_error()
    {
        using var dataset = TestDataset.Empty();

        SweepRun run = dataset.Sweep();

        run.ExitCode.ShouldBe(0);
        run.Aggregate.ShouldContain("| Files enumerated | 0 |");
        run.Aggregate.ShouldContain("| Population hash | `-` |");
        run.Aggregate.ShouldContain("No file was parsed.");
    }

    [Fact]
    public void AT31_The_population_hash_changes_with_the_population_and_not_with_the_order()
    {
        using TestDataset one = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx")
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "b.xlsx");
        using TestDataset renamed = TestDataset.Empty()
            .WithFixture("PARSE/legacy-xls-cfb", "input.xlsx", "a.xlsx")
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "b.xlsx");
        using TestDataset different = TestDataset.Empty()
            .WithFixture("PARSE/worksheet-stream", "input.xlsx", "a.xlsx");

        // Same bytes under different names: the same population, and the hash says so. That is
        // what makes it usable as "is this the run the aggregate describes?" for a dataset whose
        // filenames the report is forbidden from repeating.
        string population = Hash(one.Sweep());
        population.ShouldBe(Hash(renamed.Sweep()));
        population.ShouldNotBe(Hash(different.Sweep()));
    }

    private static string Hash(SweepRun run)
    {
        Match match = PopulationHash().Match(run.Aggregate);
        match.Success.ShouldBeTrue("the aggregate should carry a population hash");
        return match.Groups[1].Value;
    }

    /// <summary>The aggregate with its one host-dependent section cut out.</summary>
    private static string Timeless(string aggregate)
    {
        int from = aggregate.IndexOf("## 7. Slowest files", StringComparison.Ordinal);
        int to = aggregate.IndexOf("## 8. FS-01 OPEN-9", StringComparison.Ordinal);
        from.ShouldBeGreaterThanOrEqualTo(0);
        to.ShouldBeGreaterThan(from);
        return string.Concat(aggregate.AsSpan(0, from), aggregate.AsSpan(to));
    }

    [GeneratedRegex("`([0-9a-f]{16})`", RegexOptions.None, matchTimeoutMilliseconds: 5000)]
    private static partial Regex ShortId();

    [GeneratedRegex(@"\| Population hash \| `([0-9a-f-]+)` \|", RegexOptions.None, matchTimeoutMilliseconds: 5000)]
    private static partial Regex PopulationHash();
}
