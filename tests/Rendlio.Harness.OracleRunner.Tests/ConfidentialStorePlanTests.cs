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
/// <para><c>export</c> is not driven here. It needs Windows, a licensed Excel and an interactive
/// session (FS-13 §2.1); what it shares with <c>plan</c> is the plan, and the plan is what decides
/// which tree an entry is exported into.</para>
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
