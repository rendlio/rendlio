using System.Net;
using System.Text.Json;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// The second leg of the promote gate: the same §13 rows, against a service that is already running
/// somewhere else.
/// </summary>
/// <remarks>
/// <para><b>What it is for.</b> The gate that moves <c>play-staging</c> to <c>play-prod</c> has two
/// questions to ask. The first is "does this build satisfy §13", which the in-process leg answers on
/// every pull request. The second is "does the thing actually deployed to staging still answer the
/// way §13 says", which no in-process composition can answer at all — a suite that boots its own
/// host is testing the assembly, not the revision. <see cref="BaseUrlVariable"/> is that seam.</para>
/// <para><b>Secrets-free, and that is a constraint rather than a nicety.</b> One environment variable
/// carrying a base URL, and nothing else: no token, no connection string, no managed identity. This
/// repository's CI has no subscription access and must not acquire any (apps-ci.yml's header), and a
/// promote gate that needed a credential could not run from here at all.</para>
/// <para><b>What the deployed leg can therefore assert, and what it cannot.</b> Without a credential
/// there is no valid Turnstile token, so no upload can be accepted — every row downstream of FS-16
/// §3.1 step 5 is unreachable, and so is every row that reads a blob, a queue, a counter table, a
/// SAS grant, a metric or the worker's tmpfs. What is left is the part of §13 that is a statement
/// about the WIRE and refuses at or above step 5:</para>
/// <list type="bullet">
/// <item><c>play-samples-gallery</c> — <c>GET /v1/samples</c> is ungated by construction.</item>
/// <item><c>play-oversized-11mb</c> — step 2 is above step 3 and step 5, so an eleven-megabyte body
/// is refused before the service ever looks at the token.</item>
/// <item><c>play-turnstile-invalid</c> — a bad token is a bad token, and against a deployed service
/// it is Cloudflare itself answering rather than a stub. This is the one row the deployed leg
/// asserts MORE strongly than the in-process one.</item>
/// </list>
/// <para>Every other row skips with <see cref="InProcessSkipReason"/>, which names this variable and
/// says why — the same discipline <c>AzuriteStorage</c> applies to a missing emulator. A skip that
/// does not say what would make it run is a hole in a suite, and this suite is a gate.</para>
/// <para><b>The name is the acceptance criterion's, not this lane's convention.</b> Every other
/// harness variable here sits outside the <c>PLAY_*</c> family on purpose — that namespace is the
/// deployed service's switches, and <c>LaneDocumentationTests</c> holds the lane README to exactly
/// the ones the service reads. This one is spelled <c>PLAY_IT_BASE_URL</c> because the acceptance
/// criterion spells it that way and an ops runbook will too. The consequence is contained rather than ignored: it is
/// documented in <c>Integration/fixtures/README.md</c> and NEVER in the lane README, and
/// <see cref="StagingLegTests"/> is what keeps it that way.</para>
/// </remarks>
internal static class StagingLeg
{
    /// <summary>The base URL of a deployed playground, or unset for the in-process leg.</summary>
    /// <remarks>
    /// A scheme and an authority, e.g. <c>https://api-staging.rendlio.com</c>. The <c>/v1/*</c> paths
    /// are the suite's own, so a value carrying one would silently address something else.
    /// </remarks>
    internal const string BaseUrlVariable = "PLAY_IT_BASE_URL";

    /// <summary>How long a request to a deployed service may take before it is a failure.</summary>
    /// <remarks>
    /// Explicit, and well under <see cref="HttpClient"/>'s hundred-second default: a promote gate
    /// that hangs for a minute and a half per row on a staging environment that is down reads as a
    /// slow gate rather than as a broken deployment.
    /// </remarks>
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    private static readonly Lazy<Uri?> Configured = new(Read, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The deployed base, or <see langword="null"/> when this is the in-process leg.</summary>
    /// <exception cref="InvalidOperationException">The variable is set to something unusable.</exception>
    internal static Uri? BaseUrl => Configured.Value;

    /// <summary>Whether this run is the deployed leg.</summary>
    internal static bool IsConfigured => BaseUrl is not null;

    /// <summary>
    /// Why a row that needs the in-process composition must not run, or <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// Non-null exactly when the deployed leg is configured. The rows this skips are not weaker rows
    /// — they are the ones whose assertions are about a blob, a queue, a table, a grant, a metric or
    /// a tmpfs, none of which a caller of a deployed service can see without a credential.
    /// </remarks>
    internal static string? InProcessSkipReason => SkipReasonFor(IsConfigured);

    /// <summary>The skip decision, as a function of its one input.</summary>
    /// <param name="isDeployed">Whether <see cref="BaseUrlVariable"/> named a service.</param>
    /// <returns>Why an in-process row must not run, or <see langword="null"/> when it must.</returns>
    /// <remarks>
    /// Separated from <see cref="InProcessSkipReason"/> so <see cref="StagingLegTests"/> can pin the
    /// rule without exporting a process-global environment variable that xUnit's parallel classes
    /// would race on — which would make the guard less trustworthy than the thing it guards. Same
    /// shape, same reason, as <c>AzuriteStorage.SkipReasonFor</c>.
    /// </remarks>
    internal static string? SkipReasonFor(bool isDeployed) =>
        isDeployed
            ? BaseUrlVariable
              + " is set, so this run is the promote gate's DEPLOYED leg and this row is one of the"
              + " ones that leg cannot ask. Its assertions are about storage the caller cannot read,"
              + " an in-process recorder, or a setting only the revision can change. Unset "
              + BaseUrlVariable
              + " to run the whole table in process."
            : null;

    /// <summary>
    /// Why a row that runs on EITHER leg must not run, or <see langword="null"/> when it must.
    /// </summary>
    /// <remarks>
    /// On the deployed leg, never. Otherwise it is the emulator's own decision, unchanged — such a
    /// row still boots a host and still reads this suite's storage when it runs in process.
    /// </remarks>
    internal static string? DeployedSkipReason => IsConfigured ? null : ServiceEmulator.SkipReason;

    /// <summary>A client bound to the deployed base.</summary>
    /// <returns>The client. The caller owns it.</returns>
    /// <exception cref="InvalidOperationException">This is not the deployed leg.</exception>
    internal static HttpClient CreateClient() =>
        new()
        {
            BaseAddress = BaseUrl ?? throw new InvalidOperationException(
                BaseUrlVariable + " is not set, so there is no deployed service to bind a client to."),
            Timeout = RequestTimeout,
        };

    /// <summary>
    /// Asks the deployed service's health route once, so a wrong base fails saying so.
    /// </summary>
    /// <param name="client">A client from <see cref="CreateClient"/>.</param>
    /// <returns>A task that completes when the service has answered.</returns>
    /// <remarks>
    /// Without this a mistyped base turns every deployed row into its own confusing failure — a 404
    /// where a 403 was expected, or a connection refused attributed to whichever row ran first. FS-16
    /// gives <c>/health</c> no authentication, so this needs no credential either.
    /// </remarks>
    internal static async Task ProbeAsync(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        HttpResponseMessage response;
        try
        {
            response = await client.GetAsync(new Uri(Endpoints.HealthEndpoint.Path, UriKind.Relative))
                .ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is HttpRequestException or TaskCanceledException)
        {
            throw Unreachable(failure);
        }

        using (response)
        {
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw Unreachable(null, "it answered " + (int)response.StatusCode);
            }

            string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            JsonDocument body;
            try
            {
                body = JsonDocument.Parse(text);
            }
            catch (JsonException failure)
            {
                // ROUND 2 [Low]: a 200 carrying something that is not a health document is exactly
                // the case this probe's message was written for — an ingress error page, a login
                // redirect that resolved, a CDN's own 200. Unguarded, the operator got a raw
                // JsonException from a helper they have never heard of instead of the sentence
                // naming the variable.
                throw Unreachable(failure, "it answered 200 with something that is not JSON");
            }

            using (body)
            {
                string? service = body.RootElement.TryGetProperty("service", out JsonElement named)
                    ? named.GetString()
                    : null;

                if (service != Endpoints.HealthEndpoint.ServiceName)
                {
                    // A base URL that answers /health with somebody else's health document is the
                    // failure this probe is really for: it is the shape a copy-pasted hostname takes.
                    throw Unreachable(null, $"its /health names '{service}' rather than '{Endpoints.HealthEndpoint.ServiceName}'");
                }
            }
        }
    }

    private static Uri? Read() => ReadFor(Environment.GetEnvironmentVariable(BaseUrlVariable));

    /// <summary>Parses and validates a configured base, as a function of its one input.</summary>
    /// <param name="configured">The raw value, or null/blank for the in-process leg.</param>
    /// <returns>The base, or <see langword="null"/> when this is the in-process leg.</returns>
    /// <exception cref="InvalidOperationException">The value is set to something unusable.</exception>
    /// <remarks>
    /// Internal and separate for the same reason <see cref="SkipReasonFor"/> is: the guard has to be
    /// able to try a mistyped value without exporting one.
    /// </remarks>
    internal static Uri? ReadFor(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return null;
        }

        string trimmed = configured.Trim();

        // Refused rather than ignored, which is the same call AzuriteStorage makes about a mistyped
        // override: a promote gate that silently fell back to the in-process leg because somebody
        // typed the hostname wrong would report green over the deployed question never being asked.
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? parsed)
            || (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp)
            || parsed.AbsolutePath != "/"
            || parsed.Query.Length != 0
            || parsed.Fragment.Length != 0
            || parsed.UserInfo.Length != 0)
        {
            throw new InvalidOperationException(
                BaseUrlVariable + "='" + trimmed + "' is not usable: it must be an absolute http(s)"
                + " base with no path, query, fragment or user information — the /v1/* paths are the"
                + " suite's own, and a base carrying one would address something else. Example:"
                + " https://api-staging.rendlio.com");
        }

        return parsed;
    }

    private static InvalidOperationException Unreachable(Exception? failure, string? because = null) =>
        new(
            "the deployed playground named by "
            + BaseUrlVariable
            + "='"
            + BaseUrl
            + "' did not answer its health route"
            + (because is null ? string.Empty : " — " + because)
            + ". The promote gate's deployed leg has nothing to assert against; check the base URL"
            + " and that the revision is running. Unset "
            + BaseUrlVariable
            + " to run the whole §13 table in process instead.",
            failure);
}

/// <summary>
/// A <see cref="FactAttribute"/> for a §13 row that runs on EITHER leg of the promote gate.
/// </summary>
/// <remarks>
/// In process it needs the emulator, exactly like <see cref="ServiceFactAttribute"/>; against a
/// deployed base it needs nothing but the base. See <see cref="StagingLeg"/> for which three rows
/// carry one and why the rest cannot.
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class DeployedFactAttribute : FactAttribute
{
    /// <summary>Initialises the attribute, reading both decisions once for the process.</summary>
    public DeployedFactAttribute()
    {
        Skip = StagingLeg.DeployedSkipReason;
    }
}

/// <summary>
/// The playground a row is talking to: this suite's own host, or the one
/// <see cref="StagingLeg.BaseUrlVariable"/> names.
/// </summary>
/// <remarks>
/// Only the rows that run on both legs go through this. Everything else takes a
/// <see cref="ServiceStack"/> directly and is skipped on the deployed leg, because everything else
/// asserts about something a caller cannot see.
/// </remarks>
internal sealed class PlaygroundUnderTest
{
    private PlaygroundUnderTest(HttpClient client, bool isDeployed)
    {
        Client = client;
        IsDeployed = isDeployed;
    }

    /// <summary>A client whose base address is the service under test.</summary>
    internal HttpClient Client { get; }

    /// <summary>Whether that service is a deployed one rather than this process's own.</summary>
    /// <remarks>
    /// Read by a row only to say so in an assertion message. A row that BRANCHED on it would be two
    /// rows wearing one name, and the §13 claims these three carry are the same on either leg.
    /// </remarks>
    internal bool IsDeployed { get; }

    /// <summary>The deployed service, probed once.</summary>
    /// <param name="client">The client to adopt. This type takes ownership for the process.</param>
    /// <returns>The service under test.</returns>
    internal static async Task<PlaygroundUnderTest> DeployedAsync(HttpClient client)
    {
        await StagingLeg.ProbeAsync(client).ConfigureAwait(false);
        return new PlaygroundUnderTest(client, isDeployed: true);
    }

    /// <summary>This process's own host, from a shared composition.</summary>
    /// <param name="stack">The shared stack.</param>
    /// <returns>The service under test.</returns>
    internal static PlaygroundUnderTest InProcess(ServiceStack stack)
    {
        ArgumentNullException.ThrowIfNull(stack);
        return new PlaygroundUnderTest(stack.Client, isDeployed: false);
    }

    /// <summary>Posts an FS-16 §3.1 multipart body to one of the two POST ladders.</summary>
    /// <param name="body">The body.</param>
    /// <param name="path">Which ladder.</param>
    /// <returns>The response. The caller owns it.</returns>
    /// <remarks>
    /// No client-address header: on the deployed leg the caller's address is whatever the runner's
    /// is, and forging <c>CF-Connecting-IP</c> at a real service would be asking it to trust a header
    /// Cloudflare is supposed to set. The in-process leg therefore does not forge one either, so the
    /// two legs send the same request.
    /// </remarks>
    internal async Task<HttpResponseMessage> PostAsync(
        MultipartBody body,
        string path = Endpoints.PlaygroundEndpoints.ConversionsPath)
    {
        using var content = new ByteArrayContent(body.Bytes);
        content.Headers.TryAddWithoutValidation("Content-Type", body.ContentType);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = content,
        };

        return await Client.SendAsync(request).ConfigureAwait(false);
    }

    /// <summary>Where this row is pointed, for an assertion message.</summary>
    /// <returns>The base address, or a word for this process's own host.</returns>
    public override string ToString() =>
        IsDeployed ? Client.BaseAddress?.ToString() ?? "(deployed)" : "(in process)";
}
