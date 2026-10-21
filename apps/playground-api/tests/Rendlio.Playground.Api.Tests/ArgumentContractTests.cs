using Azure.Data.Tables;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Samples;
using Rendlio.Playground.Api.Tests.Fakes;
using Rendlio.Playground.Api.Turnstile;
using Rendlio.Playground.Telemetry;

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
    public void The_conversion_registration_refuses_null()
    {
        var services = new ServiceCollection();
        IConfiguration configuration = new ConfigurationBuilder().Build();
        var settings = PlaygroundSettings.Read(configuration);

        Should.Throw<ArgumentNullException>(() => ConversionServices.Add(null!, settings, configuration));
        Should.Throw<ArgumentNullException>(() => ConversionServices.Add(services, null!, configuration));
        Should.Throw<ArgumentNullException>(() => ConversionServices.Add(services, settings, null!));
    }

    [Fact]
    public void The_storage_adapters_refuse_a_null_client_or_a_blank_queue()
    {
        var blobs = new BlobServiceClient(new Uri("https://example.blob.core.windows.net"));
        var queues = new QueueServiceClient(new Uri("https://example.queue.core.windows.net"));

        Should.Throw<ArgumentNullException>(() => { _ = new BlobUploadStore(null!); });
        Should.Throw<ArgumentNullException>(() => { _ = new StorageConvertJobQueue(null!, "convert-jobs"); });
        Should.Throw<ArgumentException>(() => { _ = new StorageConvertJobQueue(queues, " "); });

        // Every guard above runs ahead of the SDK client, which is what makes these safe in a unit
        // run: the account below does not exist and nothing here opens a socket.
        Should.Throw<ArgumentException>(
            () => new BlobUploadStore(blobs).UploadAsync(" ", default, default).AsTask());
    }

    [Fact]
    public void The_storage_client_factory_refuses_null()
    {
        var settings = PlaygroundSettings.Read(new ConfigurationBuilder().Build());
        var credential = new DefaultAzureCredential();

        Should.Throw<ArgumentNullException>(() => StorageClients.Blobs(null!, credential));
        Should.Throw<ArgumentNullException>(() => StorageClients.Blobs(settings, null!));
        Should.Throw<ArgumentNullException>(() => StorageClients.Queues(null!, credential));
        Should.Throw<ArgumentNullException>(() => StorageClients.Queues(settings, null!));

        // And the unreachable branch is stated rather than suppressed: with no storage configured
        // there is no endpoint to build, and saying so beats a null reference.
        Should.Throw<InvalidOperationException>(() => StorageClients.Blobs(settings, credential));
        Should.Throw<InvalidOperationException>(() => StorageClients.Queues(settings, credential));
    }

    [Fact]
    public void The_job_storage_adapters_refuse_a_null_client_or_a_blank_job()
    {
        // The FS-16 §3.2 half of this class. Every other adapter on the lane has a row here and the
        // two ports the status route reads had none — while their <exception> rows say a blank job
        // identifier is refused, which is the guard that stops a composed blob path like
        // `results//status.json` from being asked for at all.
        var blobs = new BlobServiceClient(new Uri("https://example.blob.core.windows.net"));

        Should.Throw<ArgumentNullException>(() => { _ = new BlobJobStore(null!); });
        Should.Throw<ArgumentNullException>(() => { _ = new UserDelegationSasMinter(null!, TimeProvider.System); });
        Should.Throw<ArgumentNullException>(() => { _ = new UserDelegationSasMinter(blobs, null!); });
        Should.Throw<ArgumentNullException>(() => BlobJobStore.IsBlobMissing(null!));

        // Every guard above and below runs ahead of the SDK client, which is what makes these safe
        // in a unit run: the account above does not exist and nothing here opens a socket.
        var store = new BlobJobStore(blobs);

        Should.Throw<ArgumentException>(() => store.ReadStatusAsync(" ", default).AsTask());
        Should.Throw<ArgumentException>(() => store.UploadExistsAsync(" ", default).AsTask());

        // And the grant's own two, which are where "one blob, never a prefix and never the
        // container" stops being a comment: a blank blob name signs the container.
        var minter = new UserDelegationSasMinter(blobs, TimeProvider.System);

        Should.Throw<ArgumentException>(
            () => minter.MintReadOnlyAsync(
                new ArtefactGrant(" ", JobBlobs.Result("a-job"), DateTimeOffset.UnixEpoch),
                default).AsTask());
        Should.Throw<ArgumentException>(
            () => minter.MintReadOnlyAsync(
                new ArtefactGrant(JobBlobs.ResultsContainer, " ", DateTimeOffset.UnixEpoch),
                default).AsTask());
    }

    [Fact]
    public void The_job_storage_registration_refuses_null()
    {
        var services = new ServiceCollection();
        var settings = PlaygroundSettings.Read(new ConfigurationBuilder().Build());

        Should.Throw<ArgumentNullException>(() => JobStorageRegistration.AddBlobStorage(null!, settings));
        Should.Throw<ArgumentNullException>(() => JobStorageRegistration.AddBlobStorage(services, null!));
        Should.Throw<ArgumentNullException>(() => { _ = JobStorageRegistration.CreateClient(null!); });
        Should.Throw<ArgumentNullException>(() => { _ = JobStorageRegistration.CreateEmulatorClient(null!); });
    }

    [Fact]
    public void The_turnstile_verifier_refuses_null()
    {
        using ServiceProvider provider = new ServiceCollection().AddHttpClient().BuildServiceProvider();
        IHttpClientFactory clients = provider.GetRequiredService<IHttpClientFactory>();
        ILogger<TurnstileVerifier> logger = NullLogger<TurnstileVerifier>.Instance;

        Should.Throw<ArgumentNullException>(() => { _ = new TurnstileVerifier(null!, "secret", logger); });
        Should.Throw<ArgumentNullException>(() => { _ = new TurnstileVerifier(clients, null!, logger); });
        Should.Throw<ArgumentNullException>(() => { _ = new TurnstileVerifier(clients, "secret", null!); });
    }

    [Fact]
    public void The_playground_meter_refuses_a_null_factory_and_a_null_logger()
    {
        Should.Throw<ArgumentNullException>(
            () => { _ = new PlaygroundMeter(null!, NullLogger<PlaygroundMeter>.Instance); });

        using var factory = new DummyMeterFactory();
        Should.Throw<ArgumentNullException>(() => { _ = new PlaygroundMeter(factory, null!); });
    }

    [Fact]
    public async Task The_multipart_reader_refuses_a_null_request()
    {
        await Should.ThrowAsync<ArgumentNullException>(() => UploadForm.ReadAsync(null!, default));
    }

    [Fact]
    public async Task The_refusal_drain_refuses_a_null_request()
    {
        // The one exception it is allowed to have. Everything else it meets it swallows on purpose —
        // see UploadDrainTests — so a null request would otherwise be the one programming error this
        // method could hide.
        await Should.ThrowAsync<ArgumentNullException>(() => UploadForm.DrainAsync(null!, default));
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
