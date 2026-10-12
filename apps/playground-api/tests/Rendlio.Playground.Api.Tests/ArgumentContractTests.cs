using Microsoft.AspNetCore.Builder;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Errors;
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

        Should.Throw<ArgumentNullException>(() => HealthEndpoint.Map(null!));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(null!, app.Configuration, gallery, app.Logger));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(app, null!, gallery, app.Logger));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(app, app.Configuration, null!, app.Logger));
        Should.Throw<ArgumentNullException>(
            () => PlaygroundEndpoints.Map(app, app.Configuration, gallery, null!));
    }
}
