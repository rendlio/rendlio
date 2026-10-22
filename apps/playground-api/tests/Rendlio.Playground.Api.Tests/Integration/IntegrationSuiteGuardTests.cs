namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// What stops this suite reporting a pass over rows it never ran.
/// </summary>
/// <remarks>
/// <para><b>Why a gate needs this and an ordinary suite does not.</b> Every §13 row skips when no
/// emulator answers, and that skip is right: the rows run in three places and one of them
/// (<c>tools/linux-gate</c>'s SDK image) has no emulator and no daemon to start one with. But this
/// suite is also the promote gate for <c>play-staging</c> → <c>play-prod</c>, and a gate whose
/// fifteen rows can all skip while the process exits 0 is not a gate. So the skip is paired with
/// <see cref="ServiceEmulator.RequireVariable"/>, and these rows hold both ends of it.</para>
/// <para><b>Nothing here needs an emulator</b>, deliberately — these are the assertions that must
/// still hold on the day storage is missing, which is the same argument, and the same shape, as
/// <see cref="FixtureLedgerTests"/> and <c>AzuriteGuardTests</c>. They carry the suite trait so
/// that <c>--filter "Suite=integration"</c>, which is all the gate selects on, runs them: a guard
/// the gate's own filter excludes guards nothing.</para>
/// </remarks>
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
public sealed class IntegrationSuiteGuardTests
{
    [Fact]
    public void The_rows_ran_wherever_this_suite_was_asked_for_rather_than_offered()
    {
        if (!ServiceEmulator.Required)
        {
            // Unset: a developer's run, or the Linux gate's, where skipping is the intended
            // outcome. What is still asserted is that the switch is spelled the way a runbook
            // would set it — a constant nobody can reach is not a switch.
            ServiceEmulator.RequireVariable.ShouldBe("PLAYGROUND_API_REQUIRE_INTEGRATION");
            return;
        }

        if (StagingLeg.IsConfigured)
        {
            // The deployed leg asks its three rows of a running service and needs no emulator at
            // all; what must not be absent there is the base URL's own answer.
            StagingLeg.DeployedSkipReason.ShouldBeNull(
                $"{ServiceEmulator.RequireVariable} is set and so is {StagingLeg.BaseUrlVariable},"
                + " so this run is the promote gate's deployed leg — and its rows would skip");
            return;
        }

        // IsReachable rather than SkipReason: in CI the reason is null whether or not anything
        // answered, by design, so that a service container which failed to start reds the rows
        // instead of skipping them. That makes SkipReason the wrong question here — it is null on
        // exactly the run this row exists to catch. The probe's own answer is the right one.
        ServiceEmulator.IsReachable.ShouldBeTrue(
            $"{ServiceEmulator.RequireVariable} is set, so this run is one where the FS-16 §13 rows"
            + " are a requirement — and no emulator answered blobs, queues and tables within"
            + $" {ServiceEmulator.ProbeDeadline.TotalMinutes:0} minutes. Every row would have"
            + " skipped and the run would have exited 0 over the whole table never being asked.");
    }

    [Fact]
    public void Both_probes_wait_the_same_five_minutes_this_boxs_load_needs()
    {
        // The number is a measurement and not a taste, and it was taken twice on this assembly. At
        // twenty seconds the §13 rows skipped all fifteen against an emulator answering 200s
        // throughout; on a later whole-solution run the same twenty seconds skipped sixteen FS-16
        // §6 read rows while the §13 probe, on the longer clock, succeeded in the same process.
        // This is what stops either drifting back on the reasoning that "a probe should be quick".
        AzuriteStorage.ProbeDeadline.ShouldBe(TimeSpan.FromMinutes(5));

        // Held as one number rather than as two that agree today. The wider probe covers three
        // service calls where the narrow one covers a single call, so it can never want less than
        // the narrow one — an inequality that is satisfied most simply, and least breakably, by
        // their being the same value.
        ServiceEmulator.ProbeDeadline.ShouldBe(AzuriteStorage.ProbeDeadline);
    }

    [Fact]
    public void The_suite_documents_the_switch_where_it_documents_its_other_seam()
    {
        // The lane README may name only PLAY_* settings the service itself reads — this is not one,
        // and LaneDocumentationTests holds that. The fixtures README is where this suite's own
        // configuration is documented, which is the same call StagingLegTests makes for
        // PLAY_IT_BASE_URL.
        string readme = PlaygroundFixtures.SuiteReadme();

        readme.ShouldContain(ServiceEmulator.RequireVariable, Case.Sensitive);
    }
}
