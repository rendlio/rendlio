using Rendlio.Harness.Cli;

namespace Rendlio.Harness.OracleRunner.Tests;

/// <summary>
/// The runner's half of FS-13 §1.6 as amended (RE-1274): what `plan` does on the machine the
/// registered confidential store is, and what it still refuses there.
/// </summary>
/// <remarks>
/// <para>The public-mode rows are <see cref="RunnerCliTests"/>' and are left unedited — they are
/// what says RE-1274 moved nothing for CI. This class is the other arm, and no row in it depends on
/// the machine it runs on: <c>Program.Run</c> takes the machine name, a run given none is public on
/// every box, and the name below is one this class invents rather than
/// <see cref="Environment.MachineName"/> or the committed pin.</para>
/// <para><c>export</c> IS driven here, once. It needs Windows, a licensed Excel and an interactive
/// session only for the RIG (FS-13 §2.1), and <see cref="FakeRig"/> is how the rest of this suite
/// drives the verb without one. Leaving it out on the strength of "the plan is what decides which
/// tree an entry is exported into" left that decision — FS-13 <c>OPEN-16</c>, the one this change
/// makes — asserted by nothing: a plan's destination is a field, and no row read it, so reverting
/// the destination to <c>paths.oracle</c> and writing a confidential PDF into a git checkout left
/// this assembly green.</para>
/// </remarks>
public sealed class ConfidentialStorePlanTests
{
    /// <summary>The machine these configurations register. Not this one, ever.</summary>
    private const string RegisteredMachine = "SYNTHETIC-STORE-HOST";

    private const string StoreId = "CNF-0001";

    /// <summary>
    /// A rig factory that refuses to produce a rig — <see cref="RunnerCliTests"/>' own, restated
    /// here because nothing in this class may start Excel and a `plan` that tried would exit 2 at
    /// the moment it did rather than on a call log read afterwards.
    /// </summary>
    private static readonly RigFactory UnusedRig = (OracleBaseline pin, out string? failure) =>
    {
        failure = "oracle-runner: this invocation must not start a rig at all.";
        return null;
    };

    /// <summary>
    /// A factory handing back a scripted rig — <see cref="RunnerCliTests"/>' own, restated here for
    /// the one row that drives <c>export</c>. No Excel is started; the fake writes the bytes.
    /// </summary>
    /// <param name="rig">The scripted rig.</param>
    /// <returns>A factory that always produces it.</returns>
    private static RigFactory Rig(IOracleRig rig) =>
        (OracleBaseline pin, out string? failure) =>
        {
            failure = null;
            return rig;
        };

    [Fact]
    public void A_store_entry_is_queued_into_the_stores_own_oracle_tree()
    {
        // FS-13 OPEN-16's answer, at the point it decides something: the queue's destination. The
        // tree is keyed exactly like the public one, so the only difference is which root it hangs
        // off — which is what lets one reader find either.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        repo.WithStoreEntry(StoreId);

        RunnerRun run = repo.RunOn(RegisteredMachine, UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Codes.ShouldNotContain("HRN008");
        run.Stderr.ShouldContain("oracle-runner: confidential-runner mode");
        run.Stdout.ShouldContain(CorpusScanner.StorePrefix + "confidential/" + StoreId);
        run.Stdout.ShouldContain(StoreId + OracleRecord.PdfSuffix);
    }

    [Fact]
    public void The_plan_header_names_the_store_tree_a_store_entry_is_queued_into()
    {
        // The header is the one line every `plan` and `export` invocation prints, and it is a claim
        // about where the items under it go. Resolved once from `paths.oracle`, it named a CHECKOUT
        // path above a queue bound for `<store>/oracle/<build>-<channelCode>/` — the destination the
        // row above pins — so the two halves of one line disagreed on the registered machine. Same
        // class as `harness export-benchmarks` naming both run roots when it walked both.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        repo.WithEntry(CorpusScanner.PublicTierDirectory, "PUB-0001");
        repo.WithStoreEntry(StoreId);

        RunnerRun run = repo.RunOn(RegisteredMachine, UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitPass);

        // Both, on the one line: the public entry's tree is still named exactly as it was in public
        // mode, and the store's is named beside it.
        //
        // The public half is asserted POSITIONALLY and it has to be. The store's oracle root ends in
        // `/oracle`, and its baseline directory is keyed identically, so the store needle
        // `<store>/oracle/<build>-<channelCode>` CONTAINS `oracle/<build>-<channelCode>`: a
        // `ShouldContain` for the public half is satisfied from inside the store path, and deleting
        // the public half from the header outright would leave both halves of a contains-pair green
        // — this item's own defect with its roles swapped. A prefix is the one shape an absolute
        // store path cannot satisfy on either operating system.
        string header = run.Stdout.Split('\n')[0];
        header.ShouldStartWith("oracle/" + TestRepo.Baseline.Directory + " and ");
        header.ShouldContain(
            repo.Store!.Oracle.Replace('\\', '/') + "/" + TestRepo.Baseline.Directory);
    }

    [Fact]
    public void The_plan_header_names_no_checkout_tree_when_the_whole_queue_is_the_stores()
    {
        // The third arm, and the mirror of the filed defect: a queue that is entirely the store's is
        // written nowhere under `paths.oracle`, so naming that tree would be the same false claim in
        // the other direction. `Program.Tiers` and `export-benchmarks` both name the public root
        // unconditionally and are right to — a refusal describes what was SEARCHED, and both trees
        // were. This header describes what is to be WRITTEN, and `WritePlan`'s item lines carry file
        // names with no tree in them, so it is the only destination claim the verb makes.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        repo.WithStoreEntry(StoreId);

        RunnerRun run = repo.RunOn(RegisteredMachine, UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitPass);

        // The colon is the whole of the claim and is why one assertion is enough: the header is
        // `<directory>: <counts>`, so a second tree named at all would have to sit before it, and
        // this prefix is then not the prefix. No `ShouldNotContain` beside it — it would be pinning
        // the same byte twice, which is the habit this branch exists to break.
        string header = run.Stdout.Split('\n')[0];
        header.ShouldStartWith(
            repo.Store!.Oracle.Replace('\\', '/') + "/" + TestRepo.Baseline.Directory + ":");
    }

    [Fact]
    public void The_plan_header_names_no_store_tree_when_nothing_is_queued_into_one()
    {
        // The other arm, and what keeps the line above a claim rather than a decoration: a run on
        // the registered machine whose queue is entirely public names one tree, because one tree is
        // where its items go. A header keyed on "a store was resolved" rather than on the queue
        // would name a tree this run writes nothing into.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        repo.WithEntry(CorpusScanner.PublicTierDirectory, "PUB-0001");

        RunnerRun run = repo.RunOn(RegisteredMachine, UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitPass);
        run.Stderr.ShouldContain("oracle-runner: confidential-runner mode");
        run.Stdout.ShouldNotContain(repo.Store!.Oracle.Replace('\\', '/'));
    }

    [Fact]
    public void Export_writes_a_store_entrys_oracle_into_the_store_and_not_into_the_checkout()
    {
        // OPEN-16's answer where it is a FILE rather than a field. The row above reads the plan's
        // rendered line, which names the entry and the PDF's file name and neither of the two roots
        // — so it is satisfied by a plan that queues a store entry into `paths.oracle`, which is a
        // confidential PDF written into a git checkout and the one outcome FS-13 §1.6 exists to
        // prevent. Nothing else in either assembly reads the destination: it is
        // `ExportItem.OraclePath`, and only `export` opens it.
        //
        // So `export` is driven, with the same fake rig the rest of this suite uses — the verb needs
        // an interactive Excel only for the rig, and there is none here.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        repo.WithStoreEntry(StoreId);

        using var rig = new FakeRig(TestRepo.State, ScriptedAttempt.Exported);
        RunnerRun run = repo.RunOn(RegisteredMachine, Rig(rig), null, "export");

        run.ExitCode.ShouldBe(Program.ExitPass);

        // Keyed exactly like the public tree — `<build>-<channelCode>/<id>.pdf` — under the store's
        // own oracle root, which is what lets one reader find either.
        string stored = Path.Combine(repo.Store!.Oracle, TestRepo.Baseline.Directory);
        File.Exists(Path.Combine(stored, StoreId + OracleRecord.PdfSuffix)).ShouldBeTrue(
            "a store entry's oracle belongs under <store>/oracle/<build>-<channelCode>/.");
        File.Exists(Path.Combine(stored, StoreId + OracleRecord.FileSuffix)).ShouldBeTrue(
            "the sidecar goes where its PDF goes; a record in the other tree names a file "
                + "that is not beside it.");

        // And the checkout's oracle root was not so much as created: nothing derived from a
        // confidential workbook may be written into a repository.
        Directory.Exists(repo.OracleRoot).ShouldBeFalse(
            "paths.oracle is in a checkout, which is removed — and published before it is.");
    }

    [Fact]
    public void An_entry_in_a_checkout_is_still_HRN008_on_the_registered_machine()
    {
        // A git checkout is not the store on any machine: it is removed, and §1.6's KILL clause
        // needs one known location. This is the arm that keeps the amended rule one rule — the
        // refusal is "confidential, and not in the store" rather than "confidential" alone.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        repo.WithEntry(CorpusScanner.ConfidentialTierDirectory, StoreId);

        RunnerRun run = repo.RunOn(RegisteredMachine, UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitGateFailure);
        run.Codes.ShouldContain("HRN008");
        run.Stderr.ShouldContain(
            "HRN008: Confidential file " + StoreId + " referenced outside confidential runner paths");
    }

    [Fact]
    public void A_run_that_names_no_machine_reads_no_store_even_where_one_is_registered()
    {
        // The property every other row in this suite rests on, asserted rather than assumed. The
        // config registers a store and the store holds an entry; a run that names no machine sees
        // neither, and reports the corpus it can see.
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        repo.WithStoreEntry(StoreId);
        Directory.CreateDirectory(repo.CorpusRoot);

        RunnerRun run = repo.Run(UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldNotContain("confidential-runner mode");
        run.Stderr.ShouldContain("no export queue could be built");
    }

    [Fact]
    public void A_registered_machine_whose_store_is_missing_stops_the_plan_at_exit_2()
    {
        using var repo = new TestRepo(confidentialMachine: RegisteredMachine);
        repo.WithEntry(CorpusScanner.PublicTierDirectory, "PUB-0001");
        Directory.Delete(repo.Store!.Root, recursive: true);

        RunnerRun run = repo.RunOn(RegisteredMachine, UnusedRig, null, "plan");

        run.ExitCode.ShouldBe(Program.ExitInfrastructure);
        run.Stderr.ShouldContain("registers this machine");
        run.Stderr.ShouldContain("there is no store at");
    }
}
