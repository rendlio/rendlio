using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §8.2's "rows purged after 48 h": which rows go, which stay, and who runs the sweep.
/// </summary>
/// <remarks>
/// The retention is what turns the UTC-date salt into a boundary rather than a habit — a row that
/// outlived its 48 hours is a counter nobody can use and a record nobody promised to keep. The
/// sweep runs inside this API rather than in the B2-12 cleanup job; the lane README says so, and the
/// last test here is what keeps the registration from being dropped in a later refactor.
/// </remarks>
public sealed class RateLimitPurgeTests
{
    private const string Address = "203.0.113.7";

    [Fact]
    public async Task A_row_whose_purge_instant_has_passed_is_deleted()
    {
        var store = new InMemoryRateLimitCounterStore();
        store.Seed("caller-a", "h-2026082213", count: 4, purgeAfter: At("2026-08-24T13:00:00Z"));

        (await store.PurgeAsync(At("2026-08-24T13:00:00Z"), default)).ShouldBe(1);

        store.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_row_whose_window_is_still_open_is_left_alone()
    {
        // The property that matters most: a sweep that could reach a live counter would hand a
        // caller a fresh quota mid-window.
        var store = new InMemoryRateLimitCounterStore();
        store.Seed("caller-a", "h-2026082413", count: 4, purgeAfter: At("2026-08-26T13:00:00Z"));

        (await store.PurgeAsync(At("2026-08-24T13:30:00Z"), default)).ShouldBe(0);

        store.Rows.Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_sweep_takes_the_old_rows_and_leaves_the_new_ones()
    {
        var store = new InMemoryRateLimitCounterStore();
        store.Seed("caller-a", "h-2026082209", count: 1, purgeAfter: At("2026-08-24T09:00:00Z"));
        store.Seed("caller-a", "d-20260822", count: 9, purgeAfter: At("2026-08-24T00:00:00Z"));
        store.Seed("caller-b", "h-2026082412", count: 2, purgeAfter: At("2026-08-26T12:00:00Z"));
        store.Seed("caller-b", "d-20260824", count: 7, purgeAfter: At("2026-08-26T00:00:00Z"));

        (await store.PurgeAsync(At("2026-08-24T12:30:00Z"), default)).ShouldBe(2);

        store.Rows.Keys.Select(key => key.RowKey).Order(StringComparer.Ordinal)
            .ShouldBe(["d-20260824", "h-2026082412"]);
    }

    [Fact]
    public async Task A_row_the_limiter_wrote_survives_exactly_forty_eight_hours_past_its_window()
    {
        // End to end rather than from a seed: the limiter writes the purge instant and the sweep
        // reads it, and a disagreement between the two would be invisible to either test alone.
        var store = new InMemoryRateLimitCounterStore();
        var clock = new TestClock("2026-08-24T13:20:00Z");
        var limiter = new FixedWindowRateLimiter(
            store, clock, new RecordingLogger<FixedWindowRateLimiter>(), 10, 30);

        (await limiter.TryAcquireAsync(Address, default)).IsAllowed.ShouldBeTrue();
        store.Rows.Count.ShouldBe(2, "one hour counter and one day counter");

        // A second short of the horizon for the hour row (window opened 13:00, so 2026-08-26T13:00).
        (await store.PurgeAsync(At("2026-08-26T12:59:59Z"), default)).ShouldBe(
            1, "the day row's window opened at midnight, so its horizon passed thirteen hours ago");

        (await store.PurgeAsync(At("2026-08-26T13:00:00Z"), default)).ShouldBe(1);
        store.Rows.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_sweep_is_idempotent()
    {
        // Every replica sweeps the whole table, deliberately, so a second sweep over rows a first
        // already took must be a no-op rather than a failure.
        var store = new InMemoryRateLimitCounterStore();
        store.Seed("caller-a", "h-2026082213", count: 4, purgeAfter: At("2026-08-24T13:00:00Z"));

        (await store.PurgeAsync(At("2026-08-24T13:00:00Z"), default)).ShouldBe(1);
        (await store.PurgeAsync(At("2026-08-24T13:00:00Z"), default)).ShouldBe(0);
    }

    [Fact]
    public async Task The_first_sweep_does_not_wait_a_whole_interval()
    {
        // "Rows purged after 48 h" is only enforced if the sweep actually RUNS, and a plain
        // PeriodicTimer first ticks one whole period in. On a deployment whose replicas live less
        // than that — an app that scales to zero when idle, or a deploy cadence under six hours —
        // every replica would start its own six-hour clock and none would ever reach a first tick,
        // so the rows would accumulate with nothing to say so. Nothing in this repo establishes
        // that a replica lives six hours, so the schedule must not assume one does.
        var store = new InMemoryRateLimitCounterStore();
        store.Seed("caller-a", "h-2026082213", count: 4, purgeAfter: At("2026-08-24T13:00:00Z"));

        // The clock is stopped, so the sweep's CUTOFF is exactly that instant and the assertion is
        // not a race against the wall clock. The schedule itself runs on the real timer — TestClock
        // overrides GetUtcNow and leaves TimeProvider.CreateTimer at its base implementation — and
        // is shortened here so that proving this costs a millisecond rather than half a minute.
        using var service = new RateLimitPurgeService(
            store,
            new TestClock("2026-08-24T13:00:00Z"),
            new RecordingLogger<RateLimitPurgeService>())
        {
            FirstSweepDelay = TimeSpan.FromMilliseconds(1),
        };

        await service.StartAsync(CancellationToken.None);

        try
        {
            await WaitUntilAsync(() => store.Rows.Count == 0);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }

        store.Rows.ShouldBeEmpty("the first sweep ran without waiting a whole interval first");
    }

    [Fact]
    public void The_first_sweep_is_scheduled_far_inside_one_interval()
    {
        // The two things the startup delay has to be. Not zero: a cold start has better things to
        // do than scan a table. Far short of the interval: otherwise a replica shorter-lived than
        // an interval sweeps never, which is the case the interval on its own gets wrong.
        RateLimitPurgeService.StartupDelay.ShouldBeGreaterThan(TimeSpan.Zero);
        RateLimitPurgeService.StartupDelay.ShouldBeLessThan(RateLimitPurgeService.SweepInterval / 10);
    }

    [Fact]
    public void The_sweep_interval_is_shorter_than_the_retention()
    {
        // Otherwise the retention number would be a rounding of itself: a row lives at most one
        // interval past its horizon, so six hours against forty-eight puts the real ceiling at 54.
        RateLimitPurgeService.SweepInterval.ShouldBeLessThan(FixedWindowRateLimiter.Retention);
        RateLimitPurgeService.SweepInterval.ShouldBe(TimeSpan.FromHours(6));
    }

    [Fact]
    public void The_sweep_is_registered_when_a_storage_account_is_and_not_otherwise()
    {
        // The lane README says the sweep lives here rather than in B2-12, so B2-12 does not land a
        // second one over the same table. A registration nothing asserts is a registration a
        // refactor drops.
        // Both halves go through the suite's storage mask
        // (PlaygroundServer.ConfigurationWithoutAmbientStorage), so what decides this test is the
        // setting it names and never one the developer's shell exported. Measured before it was
        // added: with PLAY_STORAGE_ACCOUNT set the half below failed the boot on "both are set",
        // and with PLAY_STORAGE_EMULATOR set the unconfigured half found the sweep registered.
        using (WebApplication configured = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(PlaygroundServer.ConfigurationWithoutAmbientStorage(
                (PlaygroundSettings.StorageEmulatorKey, "UseDevelopmentStorage=true")))))
        {
            // Built, never started: constructing the hosted service opens no connection, and
            // starting it would put a timer against Azurite into a unit-test run.
            configured.Services.GetServices<IHostedService>()
                .OfType<RateLimitPurgeService>().ShouldHaveSingleItem();
        }

        using WebApplication unconfigured = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(PlaygroundServer.ConfigurationWithoutAmbientStorage()));

        unconfigured.Services.GetServices<IHostedService>()
            .OfType<RateLimitPurgeService>().ShouldBeEmpty(
                "with no storage account there is no table to sweep");
    }

    [Fact]
    public async Task A_sweep_that_cannot_reach_the_table_warns_and_leaves_the_host_running()
    {
        // An unhandled exception out of ExecuteAsync stops the whole app by default, so an
        // unreachable table would take GET /v1/samples down with the retention sweep — the gallery
        // the island falls back TO. Only RequestFailedException is caught, so this proves the
        // transport failure is survivable without also claiming a bug in the sweep would be.
        var store = new InMemoryRateLimitCounterStore { Unreachable = true };
        var logger = new RecordingLogger<RateLimitPurgeService>();

        using var service = new RateLimitPurgeService(store, new TestClock("2026-08-24T13:00:00Z"), logger)
        {
            FirstSweepDelay = TimeSpan.FromMilliseconds(1),
            SweepPeriod = TimeSpan.FromMilliseconds(5),
        };

        await service.StartAsync(CancellationToken.None);

        try
        {
            await WaitUntilAsync(() => logger.Lines.Count > 0);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }

        logger.All.ShouldContain("Warning", Case.Sensitive);
        logger.All.ShouldContain("retention sweep", Case.Insensitive);

        // ExecuteTask is how a BackgroundService reports having died. Faulted here would mean the
        // host had been told to stop.
        service.ExecuteTask.ShouldNotBeNull().IsFaulted.ShouldBeFalse("a warned sweep is not a stopped host");
    }

    [Fact]
    public async Task Stopping_the_host_ends_the_sweep_rather_than_faulting_it()
    {
        // The timer waits on the stopping token, so a shutdown cancels it mid-wait. That has to end
        // the loop cleanly: a BackgroundService whose ExecuteAsync faults on the way down turns
        // every deploy into an error in the revision's last log lines.
        var store = new InMemoryRateLimitCounterStore();

        using var service = new RateLimitPurgeService(
            store,
            new TestClock("2026-08-24T13:00:00Z"),
            new RecordingLogger<RateLimitPurgeService>())
        {
            FirstSweepDelay = TimeSpan.FromMinutes(5),
        };

        await service.StartAsync(CancellationToken.None);
        await service.StopAsync(CancellationToken.None);

        service.ExecuteTask.ShouldNotBeNull().IsFaulted.ShouldBeFalse();
        store.Operations.ShouldBe(0, "the first tick had not come round yet");
    }

    [Fact]
    public async Task A_cancelled_sweep_is_abandoned()
    {
        var store = new InMemoryRateLimitCounterStore();
        store.Seed("caller-a", "h-2026082213", count: 4, purgeAfter: At("2026-08-24T13:00:00Z"));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => store.PurgeAsync(At("2026-08-24T13:00:00Z"), cancelled.Token));

        store.Rows.Count.ShouldBe(1, "rows already deleted stay deleted, and none had been");
    }

    [Fact]
    public void The_sweep_refuses_a_null_dependency()
    {
        var store = new InMemoryRateLimitCounterStore();
        var clock = new TestClock("2026-08-24T13:20:00Z");
        var logger = new RecordingLogger<RateLimitPurgeService>();

        Should.Throw<ArgumentNullException>(() => new RateLimitPurgeService(null!, clock, logger));
        Should.Throw<ArgumentNullException>(() => new RateLimitPurgeService(store, null!, logger));
        Should.Throw<ArgumentNullException>(() => new RateLimitPurgeService(store, clock, null!));
    }

    /// <summary>Polls until <paramref name="condition"/> holds, or gives up.</summary>
    /// <remarks>
    /// A bounded poll rather than a fixed wait: it returns as soon as the sweep has run, which is a
    /// millisecond or two, and the ceiling exists only so that a schedule which never fires fails
    /// the test instead of hanging the suite.
    /// </remarks>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20));
        }
    }

    private static DateTimeOffset At(string iso8601) => DateTimeOffset.Parse(
        iso8601,
        CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
