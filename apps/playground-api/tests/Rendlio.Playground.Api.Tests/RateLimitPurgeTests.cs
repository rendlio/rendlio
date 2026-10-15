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
        using (WebApplication configured = PlaygroundApiHost.Build(
            [],
            builder => builder.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [PlaygroundSettings.StorageEmulatorKey] = "UseDevelopmentStorage=true",
            })))
        {
            // Built, never started: constructing the hosted service opens no connection, and
            // starting it would put a timer against Azurite into a unit-test run.
            configured.Services.GetServices<IHostedService>()
                .OfType<RateLimitPurgeService>().ShouldHaveSingleItem();
        }

        using WebApplication unconfigured = PlaygroundApiHost.Build([]);

        unconfigured.Services.GetServices<IHostedService>()
            .OfType<RateLimitPurgeService>().ShouldBeEmpty(
                "with no storage account there is no table to sweep");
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

    private static DateTimeOffset At(string iso8601) => DateTimeOffset.Parse(
        iso8601,
        CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
}
