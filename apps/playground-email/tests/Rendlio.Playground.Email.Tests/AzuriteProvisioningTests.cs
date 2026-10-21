using System.Globalization;

namespace Rendlio.Playground.Email.Tests;

/// <summary>
/// The retry policy <see cref="AzuriteFixture.InitializeAsync"/> starts a container under.
/// </summary>
/// <remarks>
/// <para><b>Hermetic on purpose, and that is the whole reason the policy is a separate method.</b>
/// The failure it exists for — Testcontainers' cleanup sidecar missing its own initialisation
/// deadline while a second solution-wide run competed for the box — is not something a test can ask
/// for. What a test CAN pin is the policy that survives it: that a failed attempt is followed by
/// another, that a success is not repeated, and that giving up reports every attempt. So these rows
/// drive <see cref="AzuriteFixture.ProvisionAsync"/> with a delegate instead of a daemon, carry no
/// <c>Storage</c> trait, and run in <c>tools/linux-gate</c> and anywhere else.</para>
/// <para><b>A delegate row cannot see the budget the fixture actually uses.</b> Every row below
/// hands <see cref="AzuriteFixture.ProvisionAsync"/> a budget of its own, so all of them stay green
/// with <see cref="AzuriteFixture.ProvisioningAttempts"/> edited to 1 — and the nine storage rows go
/// straight back to being one contended sidecar away from red. The policy and the numbers it is
/// applied with are two different claims, and
/// <see cref="The_provisioning_budget_is_more_than_one_attempt_and_waits_between_them"/> is the one
/// that pins the second.</para>
/// <para><b>What they are not.</b> Nothing here says the retry fixes the measured failure — only a
/// loaded box says that.</para>
/// </remarks>
public sealed class AzuriteProvisioningTests
{
    /// <summary>No delay between attempts: every row here is about counting, not about waiting.</summary>
    private static readonly TimeSpan Immediately = TimeSpan.Zero;

    /// <summary>The two numbers the fixture applies the policy with.</summary>
    /// <remarks>
    /// Asserted as relationships rather than as literals, and deliberately not in the half of the
    /// convention that pins one. <c>EmailJobSettings.VisibilityTimeout</c> gets a
    /// <c>ShouldBe(FromSeconds(90))</c> next to its inequality because 90 is *derived* — move it and
    /// the derivation is what broke. Neither number here is derived from anything: 3 and 2 s are a
    /// judgement about how long a contended sidecar takes, and a later run that tunes them to 4 and
    /// 3 s should not have to edit a test. What must not change is that there is more than one
    /// attempt and that something waits between them, because those are the two properties the nine
    /// storage rows depend on.
    /// </remarks>
    [Fact]
    public void The_provisioning_budget_is_more_than_one_attempt_and_waits_between_them()
    {
        AzuriteFixture.ProvisioningAttempts.ShouldBeGreaterThan(
            1,
            "one attempt is the bug: a single contended Ryuk start fails all nine storage rows at once");

        AzuriteFixture.BetweenAttempts.ShouldBeGreaterThan(
            TimeSpan.Zero,
            "a retry that fires instantly has not waited for the sidecar that was in the way");
    }

    [Fact]
    public async Task Given_an_attempt_that_fails_once_When_provisioning_runs_Then_the_next_attempt_is_made()
    {
        int attempts = 0;

        await AzuriteFixture.ProvisionAsync(3, Immediately, () =>
        {
            attempts++;
            return attempts == 1
                ? throw new InvalidOperationException("the sidecar was still starting")
                : Task.CompletedTask;
        });

        attempts.ShouldBe(2, "a transient failure must cost an attempt, not the collection");
    }

    [Fact]
    public async Task Given_an_attempt_that_succeeds_When_provisioning_runs_Then_it_is_not_repeated()
    {
        int attempts = 0;

        await AzuriteFixture.ProvisionAsync(3, Immediately, () =>
        {
            attempts++;
            return Task.CompletedTask;
        });

        // The budget is a ceiling, not a schedule. A fixture that started three containers every run
        // would be paying for this fix on every green box as well as the loaded one.
        attempts.ShouldBe(1);
    }

    [Fact]
    public async Task Given_every_attempt_failing_When_the_budget_is_spent_Then_all_of_them_are_reported()
    {
        int attempts = 0;

        AggregateException failure = await Should.ThrowAsync<AggregateException>(
            AzuriteFixture.ProvisionAsync(3, Immediately, () =>
            {
                attempts++;
                throw new InvalidOperationException(
                    "attempt " + attempts.ToString(CultureInfo.InvariantCulture));
            }));

        attempts.ShouldBe(3);

        // Every attempt, not the last one. A box whose first attempt says "no such image" and whose
        // third says "the daemon is gone" has been telling you two different things, and a fixture
        // that kept only the last has thrown away the one that names the fix.
        failure.InnerExceptions.Select(inner => inner.Message)
            .ShouldBe(["attempt 1", "attempt 2", "attempt 3"]);
    }

    [Fact]
    public async Task Given_a_single_attempt_budget_When_it_fails_Then_the_failure_is_rethrown_as_itself()
    {
        // The shape the ambient-emulator path reports, and what this method did before it had a
        // budget at all: one failure is not an aggregate of one, because the reader of a red should
        // not have to unwrap a collection to reach the only thing in it.
        InvalidOperationException failure = await Should.ThrowAsync<InvalidOperationException>(
            AzuriteFixture.ProvisionAsync(1, Immediately, () => throw new InvalidOperationException("only")));

        failure.Message.ShouldBe("only");
    }

    [Fact]
    public async Task Given_an_out_of_memory_attempt_When_provisioning_runs_Then_it_is_neither_retried_nor_collected()
    {
        int attempts = 0;

        // A box that is out of memory will not start a container on the second ask. Retrying it would
        // spend the budget on a failure that cannot improve, and wrapping it would report the real
        // problem as an aggregate of storage complaints.
        await Should.ThrowAsync<StarvedBox>(
            AzuriteFixture.ProvisionAsync(3, Immediately, () =>
            {
                attempts++;
                throw new StarvedBox();
            }));

        attempts.ShouldBe(1);
    }

    [Fact]
    public async Task Given_an_attempt_budget_below_one_When_provisioning_is_asked_Then_it_refuses()
    {
        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            AzuriteFixture.ProvisionAsync(0, Immediately, () => Task.CompletedTask));
    }

    [Fact]
    public async Task Given_no_attempt_When_provisioning_is_asked_Then_it_refuses()
    {
        await Should.ThrowAsync<ArgumentNullException>(
            AzuriteFixture.ProvisionAsync(3, Immediately, null!));
    }

    /// <summary>An out-of-memory failure this suite is allowed to throw.</summary>
    /// <remarks>
    /// CA2201 forbids throwing <see cref="OutOfMemoryException"/> itself, and rightly — a real one
    /// comes from the runtime. The filter under test is <c>is not OutOfMemoryException</c>, which a
    /// derived type satisfies, so this asks the same question the runtime would without pretending to
    /// be the runtime.
    /// </remarks>
    private sealed class StarvedBox : OutOfMemoryException;
}
