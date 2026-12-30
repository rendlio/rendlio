using System.Diagnostics;
using System.Globalization;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §3.2's table: what <c>harness score</c> writes beside the scores, and what it says about a file
/// that has no score.
/// </summary>
public sealed class FirstPageTableTests
{
    private const string Id = "PUB-0001";
    private const string SecondId = "PUB-0002";
    private const string ThirdId = "PUB-0003";

    [Fact]
    public async Task A_run_writes_one_row_per_file_and_a_second_run_writes_the_same_bytes()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteEntry(SecondId, SyntheticRepo.NumberTypoPair);

        (_, string stdout, _) = await repo.Score();
        string first = File.ReadAllText(TableFile(repo, FirstPageTable.JsonFileName));
        string people = File.ReadAllText(TableFile(repo, FirstPageTable.MarkdownFileName));
        await repo.Score(jobs: 4);

        File.ReadAllText(TableFile(repo, FirstPageTable.JsonFileName)).ShouldBe(first);
        File.ReadAllText(TableFile(repo, FirstPageTable.MarkdownFileName)).ShouldBe(people);

        FirstPageTable table = FirstPageTable.Read(first).ShouldNotBeNull();
        table.Files.Select(static row => row.Id).ShouldBe([Id, SecondId]);
        table.Files[0].Likeness.ShouldBe(100.0);
        table.Files[0].Reason.ShouldBeNull();
        table.Files[1].Band.ShouldBe("D");
        table.Files[1].ReasonKind.ShouldBe(FirstReasons.Word, "a failed file names its first reason");
        table.Summary.Acceptable.ShouldBe(1);
        stdout.ShouldContain("page 1: 2 of 2 compared, alike ");
        people.ShouldContain("| " + Id + " | 100.0 | ");
    }

    [Fact]
    public async Task A_workbook_neither_side_prints_counts_against_nobody()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteEntry(SecondId, SyntheticRepo.IdenticalPair);
        Refuse(repo, SecondId, OracleRecord.PrintsNothing);
        repo.FindsNothingIn.Add(SecondId);

        (int exit, _, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitPass, stderr);
        FirstPageTable table = Table(repo);
        table.Files[1].ShouldBe(FirstPageRow.Without(SecondId, FirstPageOutcomes.NothingToPrint, null));
        table.Summary.Compared.ShouldBe(1);
        table.Summary.Likeness.ShouldBe(100.0);
        File.Exists(repo.RunFile(SecondId, ScoreDocument.FileName)).ShouldBeFalse("agreement is not a band");
    }

    [Fact]
    public async Task A_page_where_excel_prints_none_is_a_page_too_many()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        Refuse(repo, Id, OracleRecord.PrintsNothing);

        await repo.Score();

        FirstPageRow row = Table(repo).Files.Single();
        row.Likeness.ShouldBe(0.0);
        row.ExcelPages.ShouldBe(0);
        row.Band.ShouldBe("D");
        row.ReasonKind.ShouldBe(FirstReasons.NothingInExcel);
    }

    [Fact]
    public async Task A_workbook_excel_does_not_open_has_excels_reason_for_a_row_and_no_number()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteEntry(SecondId, SyntheticRepo.IdenticalPair);
        Refuse(repo, SecondId, "the format is not valid");

        (int exit, _, string stderr) = await repo.Score();

        exit.ShouldBe(Program.ExitPass);
        stderr.ShouldContain("Excel's reason: the format is not valid");
        Table(repo).Files[1].ShouldBe(
            FirstPageRow.Without(SecondId, FirstPageOutcomes.NotInExcel, "the format is not valid"));
    }

    [Fact]
    public async Task A_render_that_dies_is_not_judged_on_what_the_run_before_it_left()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        await repo.Score();
        string stale = repo.RunFile(Id, "stale.txt");
        File.WriteAllText(stale, "of an earlier run");

        await repo.Score();

        File.Exists(stale).ShouldBeFalse();
    }

    [Fact]
    public async Task The_engine_is_asked_about_the_day_and_the_country_excel_printed_in()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        string sidecar = Path.Combine(OracleTree(repo), Id + OracleRecord.FileSuffix);
        OracleRecord.TryRead(File.ReadAllText(sidecar), out OracleRecord? record, out _).ShouldBeTrue();
        File.WriteAllText(sidecar, (record! with
        {
            Day = new DateOnly(2026, 12, 29),
            Regional = new OracleRegionalSettings("M/d/yyyy", "d", "h", "/", ":", ",", "$", ".", ",", "00000409"),
        }).ToJson());

        await repo.Score();

        repo.Asked.Single().ReferenceDate.ShouldBe(new DateOnly(2026, 12, 29));
        repo.Asked.Single().Culture.ShouldBe("en-US");
        repo.Asked.Single().Deterministic.ShouldBeFalse("the option would print 1 January 2000 in a header");
    }

    [Fact]
    public void Confidential_files_are_numbers_and_never_rows()
    {
        var table = FirstPageTable.Compose(
            "1.0.2+abc",
            new OracleBaseline("16.0.1.2", "CC"),
            "ofl-only",
            [Row(Id, 80.0)],
            [Row("CNF-0001", 40.0), Row("CNF-0002", 20.0)]);

        table.Engine.ShouldBe("1.0.2");
        table.Summary.Files.ShouldBe(1);
        table.Private.ShouldNotBeNull().Likeness.ShouldBe(30.0);
        table.ToJson().ShouldNotContain("CNF-");
        table.ToMarkdown().ShouldNotContain("CNF-");
        table.ToMarkdown().ShouldContain("2 of 2 compared, alike 30.0 on average");
    }

    [Fact]
    public void Before_and_after_are_taken_over_the_files_both_runs_compared()
    {
        FirstPageTable before = Of(Row(Id, 50.0), Row(SecondId, 70.0), Row(ThirdId, 10.0));
        FirstPageTable after = Of(Row(Id, 90.0), Row(SecondId, 69.0));

        after.Against(before).ShouldBe(
        [
            "before -> after, over 2 files: alike 60.0 -> 79.5, same number of pages 2 -> 2, acceptable 2 -> 2",
            "  1 better: PUB-0001 50.0 -> 90.0",
            "  1 worse: PUB-0002 70.0 -> 69.0",
        ]);
        Of(Row(ThirdId, 1.0)).Against(after).Count.ShouldBe(1);
    }

    [Fact]
    public void What_is_worse_is_named_with_what_was_lost()
    {
        FirstPageTable before = Of(Row(Id, 50.0), Row(SecondId, 70.0), FirstPageRow.Without(ThirdId, FirstPageOutcomes.NotInExcel, null));

        Of(Row(Id, 49.5), Row(SecondId, 90.0), Row(ThirdId, 1.0)).Worse(before, everything: false).ShouldBeEmpty();
        Of(Row(Id, 49.4)).Worse(before, everything: false).ShouldBe([Id + ": page 1 50.0 -> 49.4"]);
        Of(Row(Id, 50.0) with { Pages = 3 }).Worse(before, everything: false).ShouldBe([Id + ": pages 1 -> 3 (Excel 1)"]);
        Of(Row(Id, 80.0) with { WordsMissing = 1, WordsExtra = 2 }).Worse(before, everything: false).ShouldBe([Id + ": words missing or too many 0 -> 3"]);
        Of(Row(Id, 50.0) with { Band = "D" }, Row(SecondId, 70.0) with { Band = "A" }).Worse(before, everything: false).ShouldBe([Id + ": band B -> D"]);
        Of(FirstPageRow.Without(Id, FirstPageOutcomes.NotMeasured, "see the run's log"), Row(SecondId, 1.0)).Worse(before, everything: false)
            .ShouldBe([Id + ": not measured, and the table has a number", SecondId + ": page 1 70.0 -> 1.0"]);
        Of(Row(Id, 50.0)).Worse(before, everything: true)
            .ShouldBe([SecondId + ": is in the table and was not there to be measured"]);
    }

    /// <summary>A file of which neither side prints anything has no number, and can go wrong all the same.</summary>
    [Fact]
    public void A_file_that_printed_nothing_is_worse_as_soon_as_it_does_not()
    {
        FirstPageTable before = Of(FirstPageRow.Without(Id, FirstPageOutcomes.NothingToPrint, null), Row(SecondId, 0.0) with { ExcelPages = 0 });

        Of(Row(Id, 0.0) with { ExcelPages = 0, Band = "D", Reason = "prints 1 page, Excel prints nothing" })
            .Worse(before, everything: false)
            .ShouldBe([Id + ": printed nothing, as Excel does, and now: prints 1 page, Excel prints nothing"]);
        Of(FirstPageRow.Without(Id, FirstPageOutcomes.NotMeasured, null)).Worse(before, everything: false)
            .ShouldBe([Id + ": printed nothing, as Excel does, and now: not measured"]);
        Of(FirstPageRow.Without(Id, FirstPageOutcomes.NothingToPrint, null)).Worse(before, everything: false).ShouldBeEmpty();
        Of(FirstPageRow.Without(SecondId, FirstPageOutcomes.NothingToPrint, null)).Worse(before, everything: false)
            .ShouldBeEmpty("a page too many that is gone is better");
        Of(Row(SecondId, 0.0) with { ExcelPages = 0 }).Worse(before, everything: true)
            .ShouldBe([Id + ": is in the table and was not there to be measured"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_run_is_red_when_a_file_that_printed_nothing_prints_a_page(bool printsNothing)
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteEntry(SecondId, SyntheticRepo.IdenticalPair);
        Refuse(repo, SecondId, OracleRecord.PrintsNothing);
        repo.FindsNothingIn.Add(SecondId);
        await repo.Score();
        Publish(repo, Table(repo));
        if (!printsNothing)
        {
            repo.FindsNothingIn.Remove(SecondId);
        }

        (int exit, string stdout, _) = await repo.Score(noWorse: true);

        exit.ShouldBe(printsNothing ? Program.ExitPass : Program.ExitGateFailure, stdout);
        stdout.Contains("  " + SecondId + ": printed nothing, as Excel does, and now: ", StringComparison.Ordinal).ShouldBe(!printsNothing);
    }

    /// <summary>
    /// The file from GitHub goes without a few of the workbooks, and names them. A run over it says which ones it leaves
    /// out and compares the rest; one that is missing and not named makes it red, and so does one that is named, there
    /// and worse.
    /// </summary>
    [Theory]
    [InlineData("[\"PUB-0002\"]", false, Program.ExitPass, true)]
    [InlineData("[\"PUB-0003\"]", false, Program.ExitGateFailure, false)]
    [InlineData(null, false, Program.ExitGateFailure, false)]
    [InlineData("[\"PUB-0002\"]", true, Program.ExitGateFailure, false)]
    public async Task A_workbook_that_was_left_out_is_said_and_another_missing_one_is_red(string? list, bool there, int expected, bool said)
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        if (there)
        {
            repo.WriteEntry(SecondId, SyntheticRepo.NumberTypoPair);
        }

        await repo.Score();
        Publish(repo, Table(repo) with { Files = [Table(repo).Files[0], Row(SecondId, 100.0) with { Band = "A" }] });
        if (list is not null)
        {
            File.WriteAllText(Path.Combine(repo.Root, LeftOut.FileName), list);
        }

        (int exit, string stdout, _) = await repo.Score(noWorse: true);

        exit.ShouldBe(expected, stdout);
        stdout.Contains(LeftOut.Said([SecondId]) + "\n", StringComparison.Ordinal).ShouldBe(said);
        stdout.Contains("  " + SecondId + ": ", StringComparison.Ordinal).ShouldBe(!said);
    }

    [Fact]
    public async Task The_published_table_is_not_written_where_workbooks_are_left_out()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        File.WriteAllText(Path.Combine(repo.Root, LeftOut.FileName), "[\"PUB-0002\"]");
        string published = Path.Combine(repo.Root, "data", "benchmarks");

        (int exit, _, string stderr) = await repo.Score(table: published);

        exit.ShouldBe(Program.ExitInfrastructure, stderr);
        stderr.ShouldContain("has a row for every public test workbook");
        Directory.Exists(published).ShouldBeFalse();
        (await repo.Score(table: Path.Combine(repo.Root, "artifacts", "page-1"))).Exit.ShouldBe(Program.ExitPass);
    }

    /// <summary>
    /// The nightly measures a checkout, which is without the formula library. A table taken with it would make every
    /// night red, so such a run is refused before it measures anything.
    /// </summary>
    [Theory]
    [InlineData("data/benchmarks", true, Program.ExitInfrastructure)]
    [InlineData("data/benchmarks", false, Program.ExitPass)]
    [InlineData("artifacts/page-1", true, Program.ExitPass)]
    public async Task The_published_table_is_taken_without_the_formula_library(string folder, bool library, int expected)
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        string table = Path.Combine(repo.Root, folder.Replace('/', Path.DirectorySeparatorChar));

        (int exit, _, string stderr) = await repo.Score(table: table, formulaLibrary: library);

        exit.ShouldBe(expected, stderr);
        File.Exists(Path.Combine(table, FirstPageTable.JsonFileName)).ShouldBe(expected == Program.ExitPass);
        stderr.Contains("formula library", StringComparison.Ordinal).ShouldBe(expected != Program.ExitPass);
    }

    /// <summary>
    /// The published table is written on main and carries the number of main's content. On a branch nothing is measured
    /// for it, and what is measured for oneself names no state of main's.
    /// </summary>
    [Fact]
    public async Task The_published_table_is_written_on_main_and_says_which()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        string published = Path.Combine(repo.Root, "data", "benchmarks");

        (int exit, _, string stderr) = await repo.Score(table: published, main: new MainState(null, "not here", null));
        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldBe("harness score: not here\n");
        Directory.Exists(published).ShouldBeFalse();
        repo.Asked.ShouldBeEmpty("nobody waits for a refusal");

        (await repo.Score(main: new MainState(null, "not here", null))).Exit.ShouldBe(Program.ExitPass, "it publishes nothing");
        Table(repo).State.ShouldBeNull();

        (exit, _, stderr) = await repo.Score(table: published, main: new MainState(null, null, "no main"));
        exit.ShouldBe(Program.ExitPass, stderr);
        stderr.ShouldContain("harness score: no main\n");

        (await repo.Score(table: published, main: new MainState("a1cc8675", null, null))).Exit.ShouldBe(Program.ExitPass);
        Table(repo).State.ShouldBe("a1cc8675");
        FirstPageTable.Read(File.ReadAllText(Path.Combine(published, FirstPageTable.JsonFileName))).ShouldNotBeNull().State.ShouldBe("a1cc8675");
        File.ReadAllText(Path.Combine(published, FirstPageTable.MarkdownFileName)).ShouldContain(" State of the source: `a1cc8675` ");
    }

    /// <summary>The same as it is typed: the command itself asks git, and over an engine that is not main's it writes nothing.</summary>
    [Fact]
    public void The_command_asks_git_before_it_publishes()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        string published = Path.Combine(repo.Root, "data", "benchmarks");
        Git(repo.Root, "init", "-q", "-b", "main");
        Git(repo.Root, "-c", "user.name=Rendlio", "-c", "user.email=tests@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "--allow-empty", "-m", "nothing yet");
        foreach (string file in Directory.EnumerateFiles(Path.Combine(repo.Root, ".git"), "*", SearchOption.AllDirectories))
        {
            // git writes its objects read-only, and Windows would not delete them with the repository.
            File.SetAttributes(file, FileAttributes.Normal);
        }

        ToolRun run = TestCorpus.Run("score", "--profile", repo.Profile, "--table", published, "--repo-root", repo.Root);

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stdout.ShouldBeEmpty();
        run.Stderr.ShouldStartWith(
            "harness score: The tables are written once a day from main. Name before and after in your hand-over.\n"
                + "Not main's here: spec/features.yaml");
        Directory.Exists(published).ShouldBeFalse();
    }

    /// <summary>
    /// Main has moved since the published table was written, and one's own change spoils a file that main has repaired:
    /// beside the published table that is a gain, and beside what the change started from it is named.
    /// </summary>
    [Fact]
    public async Task An_earlier_run_is_what_before_means_when_it_is_asked_for()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteEntry(SecondId, SyntheticRepo.NumberTypoPair);
        string earlier = Path.Combine(repo.Root, "artifacts", "earlier");
        await repo.Score(table: earlier);
        FirstPageTable measured = Table(repo);
        double now = measured.Files[1].Likeness.ShouldNotBeNull();
        Publish(repo, measured with { Files = [measured.Files[0], measured.Files[1] with { Likeness = now - 5.0 }] });
        File.WriteAllText(
            Path.Combine(earlier, FirstPageTable.JsonFileName),
            (measured with { Files = [measured.Files[0], measured.Files[1] with { Likeness = now + 0.1 }] }).ToJson());

        (_, string gained, _) = await repo.Score();
        (int exit, string fell, _) = await repo.Score(against: earlier, noWorse: true);

        gained.ShouldContain("  1 better: " + SecondId);
        gained.ShouldNotContain(" worse: ");
        fell.ShouldContain("  1 worse: " + SecondId, customMessage: "a tenth is a fall too");
        fell.ShouldNotContain(" better: ");
        exit.ShouldBe(Program.ExitPass, "a tenth is nothing that anybody sees");

        (exit, _, string stderr) = await repo.Score(against: Path.Combine(repo.Root, "nowhere"));
        exit.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("harness score: there is no page-1.json with the numbers of ");
    }

    [Fact]
    public void Every_file_that_falls_is_named_and_of_the_better_ones_the_first_ten()
    {
        string[] ids = [.. Enumerable.Range(1, 12).Select(static number => "PUB-00" + number.ToString("00", CultureInfo.InvariantCulture))];
        FirstPageTable low = Of([.. ids.Select(static id => Row(id, 40.0))]);
        FirstPageTable high = Of([.. ids.Select(static id => Row(id, 50.0))]);

        ids.Where(id => !low.Against(high)[1].Contains(id, StringComparison.Ordinal)).ShouldBeEmpty();
        high.Against(low)[1].ShouldEndWith(", ...");
    }

    /// <summary>What the rubric does not see is said beside its number, by the program that counts it.</summary>
    [Fact]
    public void The_acceptable_files_that_are_hardly_alike_are_counted()
    {
        Of(Row(Id, 24.9), Row(SecondId, 25.0) with { WordsMissing = 2 }, Row(ThirdId, 3.0) with { Band = "D" }).ToMarkdown()
            .ShouldContain("Of the acceptable files 1 are less than 25 alike, and in 1 a word or number is missing");
        Of(Row(Id, 25.0)).ToMarkdown().ShouldNotContain("Of the acceptable files");
    }

    /// <summary>
    /// The verdict of <c>--no-worse</c> is the published table's alone: a file the rubric rejects is no reason, as
    /// long as the table says the same of it.
    /// </summary>
    [Fact]
    public async Task The_published_table_gives_the_verdict_when_it_is_asked()
    {
        using var repo = new SyntheticRepo(signed: true);
        repo.WriteEntry(Id, SyntheticRepo.IdenticalPair);
        repo.WriteEntry(SecondId, SyntheticRepo.NumberTypoPair);

        (int without, _, string stderr) = await repo.Score(noWorse: true);
        without.ShouldBe(Program.ExitInfrastructure, "there is no table to be worse than");
        stderr.ShouldContain("--no-worse needs data/benchmarks/page-1.json");

        FirstPageTable measured = Table(repo);
        Publish(repo, measured);
        (int same, string stdout, _) = await repo.Score(noWorse: true);
        same.ShouldBe(Program.ExitPass, stdout);
        stdout.ShouldNotContain("Worse than the published table");

        Publish(repo, measured with { Files = [measured.Files[0], measured.Files[1] with { Likeness = 100.0, Band = "A" }] });
        (int worse, string said, _) = await repo.Score(noWorse: true);
        worse.ShouldBe(Program.ExitGateFailure);
        said.ShouldContain("Worse than the published table:\n  " + SecondId + ": ", customMessage: said);
        said.ShouldContain("band A -> D");

        Publish(repo, measured with { FontProfile = "another" });
        (await repo.Score(noWorse: true)).Exit.ShouldBe(Program.ExitInfrastructure, "a table of other fonts says nothing");
    }

    [Fact]
    public void A_word_out_of_a_workbook_cannot_break_the_table()
    {
        FirstPageTable table = Of(Row(Id, 1.0) with { ReasonKind = FirstReasons.Word, Reason = "'a|<b>`\u0007' is missing" });

        table.ToMarkdown().ShouldContain("'a\\|\\<b\\>\\` ' is missing |\n");
    }

    [Fact]
    public void A_table_that_does_not_read_is_no_table()
    {
        FirstPageTable.Read("not json").ShouldBeNull();
        FirstPageTable table = Of(Row(Id, 1.0));
        FirstPageTable.Read(table.ToJson()).ShouldNotBeNull().ToJson().ShouldBe(table.ToJson());

        string older = table.ToJson().Replace("  \"state\": null,\n", string.Empty, StringComparison.Ordinal);
        older.ShouldNotContain("state");
        FirstPageTable.Read(older).ShouldNotBeNull().Files.ShouldBe(table.Files, "a table from before the field is still one");
    }

    [Fact]
    public void The_files_a_run_reads_may_lie_outside_the_checkout_and_its_results_do_not()
    {
        string data = Path.Combine(Path.GetTempPath(), "measure");

        HarnessPaths paths = HarnessConfigReader.Beneath(new HarnessPaths("corpus", "oracle", "runs", "fonts"), data);

        paths.Corpus.ShouldBe(Path.Combine(data, "corpus"));
        paths.Oracle.ShouldBe(Path.Combine(data, "oracle"));
        paths.Fonts.ShouldBe(Path.Combine(data, "fonts"));
        paths.Runs.ShouldBe("runs");
    }

    private static void Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git", arguments) { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true };
        using Process process = Process.Start(start).ShouldNotBeNull();
        process.WaitForExit();
        process.ExitCode.ShouldBe(0);
    }

    private static FirstPageRow Row(string id, double likeness) =>
        new(id, FirstPageOutcomes.Compared, likeness, 1, 1, 0, 0, "B", null, null);

    private static FirstPageTable Of(params FirstPageRow[] rows) =>
        FirstPageTable.Compose("1.0.2", new OracleBaseline("16.0.1.2", "CC"), "ofl-only", rows, []);

    private static FirstPageTable Table(SyntheticRepo repo) =>
        FirstPageTable.Read(File.ReadAllText(TableFile(repo, FirstPageTable.JsonFileName))).ShouldNotBeNull();

    private static void Publish(SyntheticRepo repo, FirstPageTable table)
    {
        string folder = Directory.CreateDirectory(Path.Combine(repo.Root, "data", "benchmarks")).FullName;
        File.WriteAllText(Path.Combine(folder, FirstPageTable.JsonFileName), table.ToJson());
    }

    private static string TableFile(SyntheticRepo repo, string name) =>
        Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(repo.RunFile(Id, name))!)!, name);

    private static string OracleTree(SyntheticRepo repo) => Path.Combine(
        repo.Root, "oracle", SyntheticRepo.Build + "-" + SyntheticRepo.Channel);

    // What the exporter leaves for a workbook it has no PDF of.
    private static void Refuse(SyntheticRepo repo, string id, string reason)
    {
        File.Delete(Path.Combine(OracleTree(repo), id + OracleRecord.PdfSuffix));
        File.Delete(Path.Combine(OracleTree(repo), id + OracleRecord.FileSuffix));
        File.WriteAllText(Path.Combine(OracleTree(repo), id + OracleRecord.RefusedSuffix), reason + "\n");
    }
}
