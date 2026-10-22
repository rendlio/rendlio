namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The guard around the storage-backed tests: never skipped in CI, and the skip that IS allowed
/// says how to undo it.
/// </summary>
/// <remarks>
/// Nothing here needs an emulator, which is the point — these are the assertions that would still
/// have to hold on the day the emulator is missing, and they are what keeps a suite with holes in
/// it from reading as a green one. This lane allows exactly one skip, bounded here.
/// exactly one, bounded here. <see cref="AzuriteStorage"/> has the argument for the difference.
/// </remarks>
public sealed class AzuriteGuardTests
{
    [Fact]
    public void A_ci_run_never_skips_a_storage_test()
    {
        // The whole reason a skip is tolerable at all. `apps-ci.yml`'s playground job runs Azurite
        // as a service container, so an unreachable emulator there is a broken job — and a job that
        // answered it with a skip would report green over tests that never ran.
        AzuriteStorage.SkipReasonFor(reachable: false, runsInCi: true).ShouldBeNull();
        AzuriteStorage.SkipReasonFor(reachable: true, runsInCi: true).ShouldBeNull();
    }

    [Fact]
    public void A_reachable_emulator_is_never_skipped_either()
    {
        AzuriteStorage.SkipReasonFor(reachable: true, runsInCi: false).ShouldBeNull();
    }

    [Fact]
    public void The_one_allowed_skip_names_the_command_that_undoes_it()
    {
        // A skip reason that only said "no storage" would leave a developer with a suite that is
        // quietly narrower than it looks and no idea what to do about it.
        string reason = AzuriteStorage.SkipReasonFor(reachable: false, runsInCi: false)
            .ShouldNotBeNull();

        reason.ShouldContain("azurite", Case.Insensitive);
        reason.ShouldContain(AzuriteStorage.OverrideVariable, Case.Sensitive);
        reason.ShouldContain("NOT skipped in CI", Case.Sensitive);
    }

    [Fact]
    public void The_attribute_skips_on_exactly_that_decision()
    {
        // The wiring, without which the assertions above would be true of a function nothing calls.
        // Read at discovery, so this compares the same value the runner acted on.
        new AzuriteFactAttribute().Skip.ShouldBe(AzuriteStorage.SkipReason);
    }

    [Fact]
    public void The_live_decision_is_the_same_rule_the_guard_pins()
    {
        // SkipReason is written to read RunsInCi first, so a CI run never spends discovery on a
        // probe whose answer cannot change the outcome — a saving that grew from twenty seconds to
        // AzuriteStorage.ProbeDeadline's five minutes when the deadline was raised. That ordering
        // makes SkipReason a second spelling of SkipReasonFor, and this is what stops the two
        // drifting apart.
        AzuriteStorage.SkipReason.ShouldBe(
            AzuriteStorage.SkipReasonFor(AzuriteStorage.IsReachable, AzuriteStorage.RunsInCi));
    }

    [Fact]
    public void The_suites_own_variables_are_outside_the_services_namespace()
    {
        // PLAY_* is the deployed service's family, and LaneDocumentationTests holds every member of
        // it against the README in both directions. A test-harness variable in that namespace would
        // either fail that test or force a README row for a setting the service does not read.
        AzuriteStorage.OverrideVariable.ShouldNotStartWith("PLAY_", Case.Sensitive);
        AzuriteStorage.CiVariable.ShouldNotStartWith("PLAY_", Case.Sensitive);
    }

    [Fact]
    public void The_development_connection_is_a_token_and_not_a_key()
    {
        // Azurite's well-known development connection resolves to a shared key inside the SDK, but
        // the string this suite holds carries none — which is what lets LaneCredentialTests scan
        // this lane for credential material and find none, with no exemption for this file.
        AzuriteStorage.DevelopmentConnection.ShouldBe("UseDevelopmentStorage=true");
        AzuriteStorage.DevelopmentConnection.ShouldNotContain("AccountKey", Case.Insensitive);
    }
}
