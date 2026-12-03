using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §Fixtures row 20 — <c>spec/fixtures/HARNESS/harness-battery-aggregate</c> — answered whole.
/// </summary>
/// <remarks>
/// <para>The fixture is a prepared battery run: a ledger, a plan, an export document and three
/// <c>score.json</c> + <c>report.json</c> pairs under one profile. The expectation is the
/// <em>whole</em> aggregate rather than a fragment of one, so the assertion is a byte comparison —
/// §1.8 rule 7 defines the document completely from the prepared inputs, and a fragment would leave
/// the one thing this row is for unchecked.</para>
/// <para>Copied into a temporary store rather than aggregated in place: the verb reads a run from
/// <c>&lt;store&gt;/battery/&lt;runId&gt;/</c> and writes <c>aggregate.json</c> beside it, and a
/// suite that let it write into <c>spec/</c> would be a suite that modifies the fixture it is
/// asserting.</para>
/// </remarks>
public sealed class BatteryAggregateFixtureTests
{
    private const string Machine = "battery-fixture-suite";

    [Fact]
    public async Task The_aggregate_over_the_fixture_is_the_expected_document_byte_for_byte_twice()
    {
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = Install(repo);
        byte[] expected = File.ReadAllBytes(
            SyntheticRepo.Fixture(HarnessBatteryFixture.Id, HarnessBatteryFixture.Expected));

        (int first, string once, string stderr) = await Aggregate(repo, runId);

        first.ShouldBe(Program.ExitPass, stderr);

        string produced = Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryDocuments.AggregateFileName);
        File.ReadAllBytes(produced).ShouldBe(expected);

        (int second, string again, _) = await Aggregate(repo, runId);

        second.ShouldBe(Program.ExitPass);
        again.ShouldBe(once);
        File.ReadAllBytes(produced).ShouldBe(expected);
    }

    [Fact]
    public async Task The_aggregate_names_no_file_and_no_machine()
    {
        // §1.8 rule 7's guard, over the one aggregate in the tree a reader can look at. The ledger
        // beside it holds five paths and five digests, and none of them is in the document.
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);

        string runId = Install(repo);
        (int exit, string stdout, string stderr) = await Aggregate(repo, runId);
        exit.ShouldBe(Program.ExitPass, stderr);

        string json = File.ReadAllText(Path.Combine(
            BatteryRunPaths.Root(repo.Store!, runId),
            BatteryDocuments.AggregateFileName));

        BatteryLedger.TryRead(
                File.ReadAllText(SyntheticRepo.Fixture(
                    HarnessBatteryFixture.Id,
                    BatteryLedger.FileName)),
                out IReadOnlyList<BatteryLedgerRow>? rows,
                out string? reason)
            .ShouldBeTrue(reason);

        foreach (BatteryLedgerRow row in rows.ShouldNotBeNull())
        {
            foreach (string text in new[] { json, stdout })
            {
                text.ShouldNotContain(row.Handle);
                text.ShouldNotContain(row.RelativePath);
                text.ShouldNotContain(row.Sha256);
            }
        }

        json.ShouldNotContain(repo.Store!.Root.Replace('\\', '/'));
        json.ShouldContain("\"runId\": \"" + runId + "\"");
    }

    [Fact]
    public async Task A_markdown_rendering_carries_the_same_numbers_and_no_more()
    {
        using var repo = new SyntheticRepo(signed: true, confidentialMachine: Machine);
        using var reports = new TempDirectory();

        string runId = Install(repo);
        string report = Path.Combine(reports.Path, "fixture-" + runId + ".json");

        (int exit, _, string stderr) = await repo.Battery(
            new BatteryRun.Options(BatteryMode.Aggregate, null, null, null, null, runId, null, report));

        exit.ShouldBe(Program.ExitPass, stderr);

        string markdown = File.ReadAllText(report + BatteryRun.MarkdownSuffix);

        markdown.ShouldContain("# Local fidelity battery — fixture — run " + runId);
        markdown.ShouldContain("| in scope | 41 |");
        markdown.ShouldContain("| macro-excluded | 7 |");
        markdown.ShouldContain("| not opened (HRN021) | 1 |");
        markdown.ShouldContain("| band D | 1 |");
        markdown.ShouldContain("| acceptable | 66.7 % |");
        markdown.ShouldContain("| C-RENDER-FAIL | 1 |");
        markdown.ShouldContain("| W1029 | 2 |");
        markdown.ShouldContain("| F-STY-fills-gradient | 2 |"); // registry:ignore
        markdown.ShouldNotContain("BAT-");
    }

    [Fact]
    public void The_fixture_ledger_is_read_by_the_reader_the_verbs_use()
    {
        // The committed bytes against the committed parser, in one row, so a ledger that stopped
        // parsing is a red here rather than three aggregate rows going quietly empty.
        BatteryLedger.TryRead(
                File.ReadAllText(SyntheticRepo.Fixture(HarnessBatteryFixture.Id, BatteryLedger.FileName)),
                out IReadOnlyList<BatteryLedgerRow>? rows,
                out string? reason)
            .ShouldBeTrue(reason);

        IReadOnlyList<BatteryLedgerRow> ledger = rows.ShouldNotBeNull();
        ledger.Count.ShouldBe(5);
        ledger.Count(row => row.ParsedCleanly).ShouldBe(4);
        ledger.Single(row => !row.ParsedCleanly).Code.ShouldBe("W8003");
    }

    [Fact]
    public void Every_fixture_digest_is_the_sha_256_of_the_path_beside_it()
    {
        // The fixture holds no workbook, so its `sha256` column describes bytes that are not here,
        // and a fabricated 64-hex constant would be indistinguishable from a measured one. The
        // fixture's construction rule — each digest is SHA-256 of that row's own relative path —
        // makes the column checkable instead, and its README states that rule. This is where it is
        // checked: without an assertion the rule is a sentence, and the next hand to edit the ledger
        // has nothing telling them the column is derived rather than decorative.
        //
        // It says nothing about the verb. A real run digests the FILE; this is the fixture holding
        // itself to how it was built, which is the only claim available where there is no file.
        BatteryLedger.TryRead(
                File.ReadAllText(SyntheticRepo.Fixture(HarnessBatteryFixture.Id, BatteryLedger.FileName)),
                out IReadOnlyList<BatteryLedgerRow>? rows,
                out string? reason)
            .ShouldBeTrue(reason);

        foreach (BatteryLedgerRow row in rows.ShouldNotBeNull())
        {
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(row.RelativePath)))
                .ShouldBe(row.Sha256, row.Handle);
        }
    }

    private static async Task<(int Exit, string Stdout, string Stderr)> Aggregate(
        SyntheticRepo repo,
        string runId) =>
        await repo.Battery(
            new BatteryRun.Options(BatteryMode.Aggregate, null, null, null, null, runId, null, null));

    /// <summary>Copies the committed fixture into this repository's store, under its own run id.</summary>
    /// <returns>The run id the fixture's plan states.</returns>
    private static string Install(SyntheticRepo repo)
    {
        string source = Path.GetDirectoryName(
            SyntheticRepo.Fixture(HarnessBatteryFixture.Id, BatteryLedger.FileName))!;

        BatteryPlanDocument plan = BatteryDocuments
            .ReadPlan(File.ReadAllText(Path.Combine(source, BatteryDocuments.PlanFileName)))
            .ShouldNotBeNull();

        string destination = BatteryRunPaths.Root(repo.Store!, plan.RunId);
        Directory.CreateDirectory(destination);

        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            if (string.Equals(relative, "README.md", StringComparison.Ordinal))
            {
                continue;
            }

            string target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }

        // The expectation itself is not part of the run — it is what the run is compared against —
        // so it does not travel into the store, where a later reader would take it for an artefact.
        File.Delete(Path.Combine(destination, HarnessBatteryFixture.Expected));

        return plan.RunId;
    }
}

/// <summary>The committed names FS-13 §Fixtures row 20 uses, in one place.</summary>
/// <remarks>
/// Spelled here rather than inline, so the three rows above and any later one read one set of names:
/// a fixture whose file names drifted would otherwise make some of them silently assert nothing.
/// </remarks>
internal static class HarnessBatteryFixture
{
    /// <summary>The fixture directory's name, which is its row id in FS-13 §Fixtures.</summary>
    internal const string Id = "harness-battery-aggregate";

    /// <summary>The expected aggregate — the whole document, not a fragment.</summary>
    internal const string Expected = "expected.battery.json";
}
