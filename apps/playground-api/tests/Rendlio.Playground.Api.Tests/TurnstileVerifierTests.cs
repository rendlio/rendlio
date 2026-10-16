using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Rendlio.Playground.Api.Tests.Fakes;
using Rendlio.Playground.Api.Turnstile;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §3.1 step 5's verifier, driven directly — the arms the ladder suite cannot reach through a
/// request.
/// </summary>
/// <remarks>
/// <para>The ladder suite proves the shape of the round trip (the endpoint, the field names, the
/// caller's address) and the two coarse failure arms (a non-2xx, an unreachable endpoint). What it
/// cannot express is what siteverify's BODY has to say for an upload to be let through, and what a
/// caller hanging up mid-verification means — both of which fail open or fail wrong rather than
/// failing loudly.</para>
/// </remarks>
public sealed class TurnstileVerifierTests
{
    [Fact]
    public async Task A_caller_who_hangs_up_unwinds_rather_than_being_recorded_as_a_failed_challenge()
    {
        // The verifier documents this: a cancellation carrying the CALLER's token is rethrown, not
        // turned into `false`. Swallowing it would answer 403 into a socket nobody is reading, log
        // a Turnstile failure that never happened, and count a `turnstile` rejection on the §9
        // dashboard for every visitor who closed the tab mid-upload.
        using var stub = StubSiteVerifyHandler.Passing();
        using ServiceProvider provider = Clients(stub);
        using var hungUp = new CancellationTokenSource();
        await hungUp.CancelAsync();

        TurnstileVerifier verifier = Verifier(provider, "a-secret");

        // What is asserted is that it THROWS, not that no round trip was started: the handler chain
        // is entered before the cancellation surfaces, and where exactly it surfaces is the HTTP
        // stack's business. The contract is that whatever comes back out of it is not `false`.
        await Should.ThrowAsync<OperationCanceledException>(
            () => verifier.VerifyAsync(ConversionHarness.Token, string.Empty, hungUp.Token));
    }

    [Theory]
    [InlineData("""{"success":true}""", true)]
    [InlineData("""{"success":false}""", false)]
    [InlineData("""{"success":"true"}""", false)]
    [InlineData("""{"success":1}""", false)]
    [InlineData("""{"success":null}""", false)]
    [InlineData("""{"succeeded":true}""", false)]
    [InlineData("{}", false)]
    [InlineData("[]", false)]
    [InlineData("true", false)]
    [InlineData("not json at all", false)]
    [InlineData("", false)]
    public async Task Only_the_boolean_true_on_success_lets_an_upload_through(string body, bool expected)
    {
        // `success` has to be JSON's `true` and nothing that merely looks like it. Every row but the
        // first is a body a lenient reading could mistake for a pass — and a pass is an upload
        // accepted from a caller who never solved the challenge.
        using var stub = new StubSiteVerifyHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        });

        using ServiceProvider provider = Clients(stub);

        bool verified = await Verifier(provider, "a-secret")
            .VerifyAsync(ConversionHarness.Token, string.Empty, CancellationToken.None);

        verified.ShouldBe(expected, body);
    }

    [Fact]
    public async Task With_no_address_to_give_the_remoteip_field_is_omitted_rather_than_sent_empty()
    {
        // `remoteip` is siteverify's OPTIONAL field. Sending it blank is not the same as not sending
        // it, and a deployment with no usable address must not have every one of its verifications
        // judged against an empty string.
        using var stub = StubSiteVerifyHandler.Passing();
        using ServiceProvider provider = Clients(stub);

        await Verifier(provider, "a-secret")
            .VerifyAsync(ConversionHarness.Token, string.Empty, CancellationToken.None);

        RecordedSiteVerify sent = stub.Requests.ShouldHaveSingleItem();

        sent.Field("secret").ShouldBe("a-secret");
        sent.Field("response").ShouldBe(ConversionHarness.Token);
        sent.Field("remoteip").ShouldBeNull();
    }

    [Fact]
    public async Task A_secret_that_is_only_whitespace_is_no_secret_at_all()
    {
        // The registration trims what it reads, so a Key Vault reference that resolved to blank —
        // or an app setting somebody typed a space into — refuses every upload instead of posting a
        // space to Cloudflare once per attacker request. Fail closed, and closed without a round
        // trip.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(secret: "   ");

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        harness.SiteVerify.Requests.ShouldBeEmpty();
        harness.Uploads.Count.ShouldBe(0);
    }

    private static TurnstileVerifier Verifier(IServiceProvider provider, string secret) =>
        new TurnstileVerifier(
            provider.GetRequiredService<IHttpClientFactory>(),
            secret,
            NullLogger<TurnstileVerifier>.Instance);

    /// <summary>
    /// A factory whose <see cref="TurnstileVerifier.HttpClientName"/> client is wired to the stub —
    /// the same seam the harness uses, so the shipped form encoding and response reading are what
    /// runs above it.
    /// </summary>
    private static ServiceProvider Clients(StubSiteVerifyHandler stub)
    {
        var services = new ServiceCollection();

        services.AddHttpClient(TurnstileVerifier.HttpClientName, client => client.Timeout = TurnstileVerifier.Timeout)
            .ConfigurePrimaryHttpMessageHandler(() => stub);

        return services.BuildServiceProvider();
    }
}
