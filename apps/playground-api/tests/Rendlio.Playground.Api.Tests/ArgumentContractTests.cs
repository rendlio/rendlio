using Azure.Data.Tables;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Samples;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The argument-validation contracts this surface claims, exercised.
/// </summary>
/// <remarks>
/// Every entry point on the service guards its arguments with
/// <see cref="ArgumentNullException.ThrowIfNull(object?, string?)"/> or
/// <see cref="ArgumentException.ThrowIfNullOrWhiteSpace(string?, string?)"/>, and each of those
/// guards is a documented <c>&lt;exception&gt;</c> on the member. Only
/// <see cref="KillSwitch.IsClosed"/>'s was covered. The guards matter here beyond tidiness: B2-08,
/// B2-09 and B2-10 compose into this same host, so a guard that silently stopped throwing would
/// turn a wiring mistake in one of those work items into a <see cref="NullReferenceException"/>
/// mid-request rather than a failure at boot.
/// </remarks>
public sealed class ArgumentContractTests
{
    private static readonly Uri AssetBase = new(PlaygroundSettings.DefaultSamplesBaseUrl);

    [Fact]
    public void The_host_and_its_settings_refuse_null()
    {
        Should.Throw<ArgumentNullException>(() => { _ = PlaygroundApiHost.Build(null!); });
        Should.Throw<ArgumentNullException>(() => { _ = PlaygroundSettings.Read(null!); });
    }

    [Fact]
    public void The_gallery_loader_refuses_null()
    {
        Should.Throw<ArgumentNullException>(() => { _ = SampleGallery.Load(null!); });
        Should.Throw<ArgumentNullException>(() => { _ = SampleGallery.Parse(null!, AssetBase); });
        Should.Throw<ArgumentNullException>(() => { _ = SampleGallery.Parse("{}", null!); });
    }

    [Fact]
    public void The_envelope_refuses_a_null_code_or_message()
    {
        // The blank cases are pinned in ErrorEnvelopeTests; null is the other half of the same
        // guard, and an envelope with no code is an error a client cannot switch on.
        Should.Throw<ArgumentNullException>(() => { _ = new ErrorEnvelope(null!, "A message."); });
        Should.Throw<ArgumentNullException>(() => { _ = new ErrorEnvelope("some_code", null!); });
    }

    [Fact]
    public void The_error_writers_refuse_a_null_context()
    {
        // Both are middleware callbacks, so the framework supplies the argument — which is exactly
        // why a guard here is cheap and a missing one would be invisible.
        Should.Throw<ArgumentNullException>(() => { _ = ApiErrors.WriteUnexpectedAsync(null!); });
        Should.Throw<ArgumentNullException>(() => { _ = ApiErrors.WriteEnvelopeAsync(null!); });
    }

    [Fact]
    public void The_route_maps_refuse_null_in_every_position()
    {
        using WebApplication app = PlaygroundApiHost.Build([]);
        SampleGalleryResponse gallery = SampleGallery.Load(AssetBase);
        IRateLimiter limiter = app.Services.GetRequiredService<IRateLimiter>();
        string header = PlaygroundSettings.DefaultClientIpHeader;

        Should.Throw<ArgumentNullException>(() => HealthEndpoint.Map(null!));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(null!, app.Configuration, gallery, app.Logger, limiter, header));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(app, null!, gallery, app.Logger, limiter, header));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(app, app.Configuration, null!, app.Logger, limiter, header));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(app, app.Configuration, gallery, null!, limiter, header));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(app, app.Configuration, gallery, app.Logger, null!, header));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(app, app.Configuration, gallery, app.Logger, limiter, null!));
    }

    [Fact]
    public void The_rate_limiting_registration_refuses_null()
    {
        var services = new ServiceCollection();
        var settings = PlaygroundSettings.Read(new ConfigurationBuilder().Build());

        Should.Throw<ArgumentNullException>(() => RateLimitingServices.Add(null!, settings));
        Should.Throw<ArgumentNullException>(() => RateLimitingServices.Add(services, null!));
    }

    [Fact]
    public void The_table_store_refuses_a_null_client_or_a_blank_table()
    {
        var service = new TableServiceClient("UseDevelopmentStorage=true");

        Should.Throw<ArgumentNullException>(() => { _ = new TableRateLimitCounterStore(null!, "RateLimits"); });
        Should.Throw<ArgumentException>(() => { _ = new TableRateLimitCounterStore(service, " "); });
    }

    [Fact]
    public async Task The_table_store_refuses_a_blank_key_before_it_reaches_the_wire()
    {
        // Every guard on this type runs ahead of the table client, which is what makes these
        // assertions safe in a unit-test run: the account below does not exist and no call here
        // opens a socket. The transport's own round trips are B2-18's Azurite leg; its documented
        // <exception> rows are checkable now, and this is the only coverage the type has above its
        // constructor.
        var store = new TableRateLimitCounterStore(
            new TableServiceClient("UseDevelopmentStorage=true"),
            PlaygroundSettings.DefaultRateLimitsTable);

        await Should.ThrowAsync<ArgumentException>(() => store.ReadAsync(" ", "h-2026082413", default));
        await Should.ThrowAsync<ArgumentException>(() => store.ReadAsync("partition", " ", default));

        await Should.ThrowAsync<ArgumentException>(
            () => store.TryCreateAsync(" ", "h-2026082413", DateTimeOffset.UnixEpoch, default));
        await Should.ThrowAsync<ArgumentException>(
            () => store.TryCreateAsync("partition", " ", DateTimeOffset.UnixEpoch, default));

        await Should.ThrowAsync<ArgumentException>(() => store.TryUpdateAsync(" ", "h-2026082413", 1, "etag", default));
        await Should.ThrowAsync<ArgumentException>(() => store.TryUpdateAsync("partition", " ", 1, "etag", default));

        // A blank ETag would make a conditional write unconditional, which is the one thing the
        // multi-replica rule rests on.
        await Should.ThrowAsync<ArgumentException>(
            () => store.TryUpdateAsync("partition", "h-2026082413", 1, " ", default));

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            () => store.TryUpdateAsync("partition", "h-2026082413", -1, "etag", default));
    }

    [Fact]
    public void The_rate_limited_result_refuses_a_delay_that_is_not_positive()
    {
        // Retry-After: 0 reads as "come straight back", which is the one thing a refused caller must
        // not do — so the guard is on the result rather than only on the decision that produced it.
        Should.Throw<ArgumentOutOfRangeException>(() => ApiErrors.RateLimitedResult(0));
        Should.Throw<ArgumentOutOfRangeException>(() => ApiErrors.RateLimitedResult(-1));
    }
}
