namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// FS-13 §1.8 rule 7's leak guard, arm by arm.
/// </summary>
/// <remarks>
/// <para>This is the guarantee the whole section rests on: §1.8's population has no ids and its
/// aggregate is meant to be published, so the rule is not "not outside the store" — which is §1.6's
/// — but "not at all", at every destination including one inside it. Six arms, and a row each,
/// because an arm that silently stopped matching would leave the aggregate looking exactly as it
/// does today.</para>
/// <para>Composed text rather than a real aggregate: the verb's own rows assert that a real one
/// carries none of these, and these assert that the guard would have seen them if it did. Both
/// halves are needed — a guard nobody can make fire is a guard nobody can trust.</para>
/// </remarks>
public sealed class BatteryLeakGuardTests
{
    private const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static BatteryIdentities Identities(
        string? machine = "DEV-PC",
        string? user = "operator") =>
        new(
            ["batch-a/0c3f1d2e-4a5b-6c7d-8e9f-a0b1c2d3e4f5"],
            "C:/Users/operator/datasets/fuse-dec2014/cc-binaries",
            "C:/rendlio-store",
            "ebd4015b27e9",
            "seed-7",
            machine,
            user);

    [Fact]
    public void A_clean_aggregate_passes()
    {
        BatteryLeakGuard.Find(
            "{\"dataset\":\"fuse\",\"runId\":\"ebd4015b27e9\",\"enumerated\":249376}",
            Identities())
            .ShouldBeNull();
    }

    [Fact]
    public void A_handle_is_refused_and_is_the_one_value_the_clause_quotes()
    {
        // A handle may be quoted because it says nothing about a file to anyone who does not hold
        // the ledger that minted it — which is the whole argument for handles existing.
        BatteryLeakGuard.Find("scored: BAT-0007", Identities())
            .ShouldNotBeNull()
            .ShouldContain("BAT-0007");
    }

    [Fact]
    public void A_ledger_path_and_its_file_name_are_both_refused()
    {
        BatteryLeakGuard.Find("worst: batch-a/0c3f1d2e-4a5b-6c7d-8e9f-a0b1c2d3e4f5", Identities())
            .ShouldNotBeNull()
            .ShouldContain("ledger path");

        // The file name alone is the identity, not the directory it sits in: a run that reported
        // "the GUID-named file that failed" would have named it.
        BatteryLeakGuard.Find("worst: 0c3f1d2e-4a5b-6c7d-8e9f-a0b1c2d3e4f5", Identities())
            .ShouldNotBeNull()
            .ShouldContain("ledger file name");
    }

    [Theory]
    [InlineData(Digest)]
    [InlineData("0123456789abcdef")]
    public void A_digest_length_hexadecimal_run_is_refused(string run)
    {
        BatteryLeakGuard.Find("sha: " + run, Identities())
            .ShouldNotBeNull()
            .ShouldContain("hexadecimal run");
    }

    [Fact]
    public void The_run_id_and_the_seed_are_the_two_values_let_through()
    {
        // Both are named in the code rather than discovered: the run id is a digest of the whole
        // population and the aggregate is about a run, and the seed is what the operator typed. A
        // seed chosen to be some file's digest is the operator publishing their own choice, which is
        // not a leak this guard can tell from a legitimate one.
        BatteryIdentities identities = Identities() with { Seed = "0123456789abcdef0123" };

        BatteryLeakGuard.Find("runId ebd4015b27e9, seed 0123456789abcdef0123", identities)
            .ShouldBeNull();
    }

    [Fact]
    public void A_count_is_not_read_as_a_digest()
    {
        // The floor is sixteen characters, which is above every count an aggregate can carry: a file
        // count of sixteen digits is not producible from a population bounded by a file system. A
        // lower floor would start refusing ordinary numbers and the guard would be switched off
        // within a day.
        BatteryLeakGuard.Find("\"enumerated\": 249376, \"inScope\": 17431", Identities()).ShouldBeNull();
    }

    [Fact]
    public void The_dir_root_and_the_store_root_are_refused_under_either_separator()
    {
        BatteryLeakGuard.Find(
            "read from C:\\Users\\operator\\datasets\\fuse-dec2014\\cc-binaries",
            Identities())
            .ShouldNotBeNull()
            .ShouldContain("--dir root");

        BatteryLeakGuard.Find("written under C:/rendlio-store", Identities())
            .ShouldNotBeNull()
            .ShouldContain("store's root");
    }

    [Fact]
    public void The_machine_and_the_account_are_refused_case_insensitively()
    {
        // OrdinalIgnoreCase, and the direction is deliberate: this guard must fail CLOSED, so
        // matching more spellings than the file system would is the safe side — the opposite of
        // ConfidentialStore.Contains, which asks whether two spellings name one file.
        BatteryLeakGuard.Find("on dev-pc", Identities())
            .ShouldNotBeNull()
            .ShouldContain("machine name");

        BatteryLeakGuard.Find("as OPERATOR", Identities(machine: null))
            .ShouldNotBeNull()
            .ShouldContain("account name");
    }

    [Fact]
    public void A_run_that_named_no_machine_still_has_the_other_five_arms()
    {
        BatteryLeakGuard.Find("BAT-0001", Identities(machine: null, user: null)).ShouldNotBeNull();
        BatteryLeakGuard.Find("counts only", Identities(machine: null, user: null)).ShouldBeNull();
    }

    [Fact]
    public void A_name_below_the_floor_does_not_fire_and_the_floor_is_stated()
    {
        // The limit, asserted rather than left implicit: a machine called "A" would otherwise make
        // the guard refuse every aggregate ever written, because "a" occurs in every sentence. Below
        // the floor the arm does not run and the other five still do.
        BatteryLeakGuard.ShortestIdentity.ShouldBe(4);

        BatteryIdentities identities = Identities(machine: "A", user: "b");

        BatteryLeakGuard.Find("a battery aggregate about a population", identities).ShouldBeNull();
        BatteryLeakGuard.Find("a battery aggregate about BAT-0001", identities).ShouldNotBeNull();
    }

    [Fact]
    public void The_refusal_is_hrn022_and_names_the_destination_without_quoting_the_leak()
    {
        // The diagnostic goes to stderr, which is a log: a refusal that printed the leaked path
        // would move the leak from the artefact into the log. What it says is which arm fired and
        // how long the value was.
        HarnessDiagnostic diagnostic = BatteryLeakGuard
            .Check(
                "worst: batch-a/0c3f1d2e-4a5b-6c7d-8e9f-a0b1c2d3e4f5",
                "docs/internal/fidelity-battery/fuse-ebd4015b27e9.json",
                Identities())
            .ShouldNotBeNull();

        diagnostic.Code.Id.ShouldBe("HRN022");
        diagnostic.IsError.ShouldBeTrue();
        diagnostic.Line.ShouldContain("docs/internal/fidelity-battery/fuse-ebd4015b27e9.json");
        diagnostic.Line.ShouldNotContain("0c3f1d2e");
    }
}
