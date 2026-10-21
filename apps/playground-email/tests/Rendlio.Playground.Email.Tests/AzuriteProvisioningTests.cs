using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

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
/// <para><b>The two rows that DO measure time measure it in the safe direction.</b> The waiting is
/// half the policy — a retry that fires instantly has asked the same contended daemon the same
/// question — and no counting row can see it, because all of them pass
/// <see cref="Immediately"/>. So one row asserts a FLOOR under the observed gap
/// (<see cref="Task.Delay(TimeSpan)"/> can be late but never early, so competition can only push the
/// measurement further into passing), and the other uses <see cref="Timeout.InfiniteTimeSpan"/> so
/// that the alternative to "did not wait" is "never returns" rather than a number. Neither one is a
/// wall-clock CEILING, which is the shape that turns a busy box into a red row and is the reason
/// this suite has been asked about load three times already.</para>
/// <para><b>What they are not.</b> Nothing here says the retry fixes the measured failure — only a
/// loaded box says that.</para>
/// </remarks>
public sealed class AzuriteProvisioningTests
{
    /// <summary>No delay between attempts: most rows here are about counting, not about waiting.</summary>
    private static readonly TimeSpan Immediately = TimeSpan.Zero;

    /// <summary>The gap the one timing row asks <see cref="AzuriteFixture.ProvisionAsync"/> for.</summary>
    private static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How much of <see cref="Gap"/> that row insists on having observed.
    /// </summary>
    /// <remarks>
    /// A fraction of it, so the verdict is not a claim about timer granularity: with the wait removed
    /// the two attempts are microseconds apart, three orders of magnitude below this, and with the
    /// wait in place the gap cannot come in under <see cref="Gap"/> at all.
    /// </remarks>
    private static readonly TimeSpan GapFloor = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// How long the infinite-wait row gives the call before deciding it is hung.
    /// </summary>
    /// <remarks>
    /// Not a performance threshold and not comparable to the wait it is guarding against: the wait
    /// is <see cref="Timeout.InfiniteTimeSpan"/>, so this only decides whether a regression reds the
    /// row or hangs the assembly. Any value works; this one is short enough not to matter.
    /// </remarks>
    private static readonly TimeSpan BeforeItCountsAsHung = TimeSpan.FromSeconds(30);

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
    public async Task Given_an_attempt_that_failed_When_the_next_one_is_made_Then_it_waited_first()
    {
        List<long> entered = [];

        await AzuriteFixture.ProvisionAsync(2, Gap, () =>
        {
            entered.Add(Stopwatch.GetTimestamp());
            return entered.Count == 1
                ? throw new InvalidOperationException("the sidecar was still starting")
                : Task.CompletedTask;
        });

        entered.Count.ShouldBe(2);

        // The gap BETWEEN the attempts, not the row's total, and the only row that sees the waiting
        // at all: every other one passes Immediately, so deleting the delay leaves all of them green
        // while the retry becomes the same contended daemon being asked the same question twice in
        // the same microsecond. The measurement is a floor, for the reason in the type's remarks.
        Stopwatch.GetElapsedTime(entered[0], entered[1])
            .ShouldBeGreaterThanOrEqualTo(
                GapFloor,
                "a retry that fires instantly has not waited for the sidecar that was in the way");
    }

    [Fact]
    public async Task Given_an_attempt_whose_task_faults_When_provisioning_runs_Then_it_costs_one_attempt()
    {
        int attempts = 0;

        // The shape production fails in. `StartAsync` is `async`, so a daemon that refuses hands
        // ProvisionAsync a faulted Task rather than throwing out of the call — a different path
        // through `await attempt()` from the synchronous throw every other row uses, even though both
        // land in the same catch. The budget rests on it, so it is measured rather than reasoned.
        await AzuriteFixture.ProvisionAsync(3, Immediately, async () =>
        {
            attempts++;
            await Task.Yield();

            if (attempts < 3)
            {
                throw new InvalidOperationException(
                    "the daemon refused attempt " + attempts.ToString(CultureInfo.InvariantCulture));
            }
        });

        attempts.ShouldBe(3, "a faulted task must cost an attempt, exactly as a synchronous throw does");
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
    public async Task Given_a_single_attempt_budget_When_it_fails_Then_there_is_nothing_left_to_wait_for()
    {
        // The other half of the waiting claim, and the half the fixture's own remarks make about the
        // Linux gate: the waits are one FEWER than the attempts, so an absent daemon costs
        // BetweenAttempts twice rather than three deadlines — and a budget of one costs nothing. That
        // is the `remaining > 1` guard, and no counting row sees it either.
        //
        // InfiniteTimeSpan rather than a long-but-finite gap on purpose. It leaves the row no
        // threshold to breach: the alternative to "did not wait" is "never returns", so the margin is
        // infinite instead of a multiple of however loaded the box is. Widen the guard by one and the
        // ambient path — which has already decided a connection string does not answer — stops
        // reporting that at all rather than reporting it late.
        Task<InvalidOperationException> provisioning = Should.ThrowAsync<InvalidOperationException>(
            AzuriteFixture.ProvisionAsync(
                1,
                Timeout.InfiniteTimeSpan,
                () => throw new InvalidOperationException("only")));

        Task settled = await Task.WhenAny(provisioning, Task.Delay(BeforeItCountsAsHung));

        settled.ShouldBeSameAs(
            provisioning,
            "a one-attempt budget must report its failure, not wait for an attempt it does not have");

        (await provisioning).Message.ShouldBe("only");
    }

    [Fact]
    public async Task Given_a_single_attempt_budget_When_it_fails_Then_the_stack_it_was_thrown_from_survives()
    {
        InvalidOperationException failure = await Should.ThrowAsync<InvalidOperationException>(
            AzuriteFixture.ProvisionAsync(1, Immediately, Refuse));

        // `throw failures[0]` instead of ExceptionDispatchInfo would rewrite this to start inside
        // ProvisionAsync, and the stack of a one-attempt failure is the whole of what it has to say:
        // the ambient path hands it to the reader as the cause of Unreachable, so the frame naming
        // WHERE the emulator was refused is the only lead in it. Asserting the message would not
        // notice — that survives either way.
        failure.StackTrace.ShouldNotBeNull()
            .ShouldContain(nameof(AzuriteProvisioningTests) + "." + nameof(Refuse));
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

    /// <summary>An attempt that refuses, from a frame the JIT is not permitted to fold away.</summary>
    /// <remarks>
    /// A named method rather than a lambda, and <see cref="MethodImplOptions.NoInlining"/> rather
    /// than a hope: a stack assertion that a Release JIT can optimise out would pass on this box's
    /// Debug build and fail on the Linux leg's Release one, which is precisely the divergence class
    /// the platform gate exists to find. With the attribute the frame is there on both.
    /// </remarks>
    /// <returns>Never — it throws.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task Refuse() => throw new InvalidOperationException("only");

    /// <summary>An out-of-memory failure this suite is allowed to throw.</summary>
    /// <remarks>
    /// CA2201 forbids throwing <see cref="OutOfMemoryException"/> itself, and rightly — a real one
    /// comes from the runtime. The filter under test is <c>is not OutOfMemoryException</c>, which a
    /// derived type satisfies, so this asks the same question the runtime would without pretending to
    /// be the runtime.
    /// </remarks>
    private sealed class StarvedBox : OutOfMemoryException;
}
