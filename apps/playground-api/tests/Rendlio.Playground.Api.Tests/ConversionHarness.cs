using System.Net;
using System.Text;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Tests.Fakes;
using Rendlio.Playground.Api.Turnstile;

namespace Rendlio.Playground.Api.Tests;

/// <summary>A composed <c>multipart/form-data</c> body and the content type that describes it.</summary>
/// <param name="Bytes">The body, exactly as it goes on the wire.</param>
/// <param name="ContentType">The <c>Content-Type</c> header value, boundary included.</param>
internal readonly record struct MultipartBody(byte[] Bytes, string ContentType);

/// <summary>
/// What came back from a post whose body the client withheld, and whether the server ever asked for
/// it.
/// </summary>
/// <param name="Response">The answer. The caller owns it.</param>
/// <param name="BodyWasSent">
/// Whether the client was asked for the body it was holding back — that is, whether the service
/// read the upload it had already decided to refuse.
/// </param>
internal readonly record struct WithheldPost(HttpResponseMessage Response, bool BodyWasSent);

/// <summary>
/// The deployed service with the FS-16 §3.1 ladder's four dependencies substituted, and the requests
/// the site island makes of it — at either POST route, because §3.4 runs the same ladder.
/// </summary>
/// <remarks>
/// <para><b>What is replaced, and nothing else:</b> the two storage ports, the clock, and the
/// siteverify TRANSPORT. The ladder, the multipart reader, the Turnstile verifier, the error
/// envelope, the CORS policy and the routing are the shipped ones — so what these suites assert is
/// what the service does rather than what a copy of it does.</para>
/// <para><b>One disposable owns the lot.</b> The stub transport is an
/// <see cref="HttpMessageHandler"/> and therefore disposable, and so is the server; holding both
/// here means a test writes one <c>await using</c> and cannot leak either.</para>
/// <para><b>The bodies are composed byte by byte</b> rather than with
/// <c>MultipartFormDataContent</c>. Two reasons: the parse-failure cases need bodies a well-behaved
/// serialiser will not produce, and a body built here is one disposable at the call site instead of
/// four.</para>
/// </remarks>
internal sealed class ConversionHarness : IAsyncDisposable
{
    /// <summary>The address every request in these suites arrives from, unless one says otherwise.</summary>
    /// <remarks>
    /// Supplied through <c>CF-Connecting-IP</c> because that is what the resolver reads behind
    /// Cloudflare — and because every request in this test assembly otherwise arrives from
    /// <c>127.0.0.1</c> and would share one FS-16 §8.2 counter across test classes.
    /// </remarks>
    internal const string Address = "203.0.113.8";

    /// <summary>A token the stub siteverify accepts or refuses; its value is never inspected.</summary>
    internal const string Token = "0.turnstile-token-for-tests";

    /// <summary>A Turnstile secret for the local loop — Cloudflare's published always-passes value.</summary>
    /// <remarks>
    /// Documented by Cloudflare as a test key. It is a published constant rather than a credential, and it is here so that
    /// "no secret means refuse everything" is not what every test in these suites is measuring.
    /// </remarks>
    internal const string TestSecret = "1x0000000000000000000000000000000AA";

    /// <summary>The clock the §4 message's <c>enqueuedUtc</c> is read from, unless a test moves it.</summary>
    internal const string DefaultClock = "2026-08-25T09:15:00Z";

    /// <summary>
    /// How long Kestrel gives itself to drain a request body the handler did not read, after which it
    /// aborts the connection.
    /// </summary>
    /// <remarks>
    /// <para><b>Measured, and it is not ours to configure.</b> Kestrel names it in its own log —
    /// <c>RequestBodyDrainTimedOut</c>, "automatic draining of the request body timed out after
    /// taking over 5 seconds" — and it is not a member of <c>KestrelServerLimits</c>, so
    /// <c>PlaygroundServer</c>'s census of that type could not have found it and this fixture cannot
    /// lift it. It is here because the only way to keep a refusal's answer out of its reach is for
    /// the service to finish reading the body itself, which is what
    /// <c>UploadForm.DrainAsync</c> does.</para>
    /// <para><b>It is the unit of a margin, never a deadline.</b> No assertion in this suite waits
    /// for it; <see cref="PostSlowlyAsync"/> multiplies it to decide how late a body's tail is, so a
    /// runtime that moved the number would make those rows slower or faster rather than wrong.</para>
    /// <para><b>The margin has to be generous, and that is measured too.</b> Five seconds is what
    /// Kestrel says, but the clock does not start when the request does — the body's head has to
    /// cross first, and the check runs on a one-second heartbeat. With the drain removed from the
    /// service and a tail 1.3 times this late, neither half of step 2 aborted; at 2.4 times, both did,
    /// with Kestrel logging <c>RequestBodyDrainTimedOut</c> each time. So 1.3 was inside the noise
    /// and the multiplier in <see cref="PostSlowlyAsync"/> is on the far side of it.</para>
    /// </remarks>
    internal static readonly TimeSpan AutomaticDrainWindow = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Puts back the request-body data rate the deployed service runs under, which this fixture
    /// otherwise nulls.
    /// </summary>
    /// <remarks>
    /// <para><b>Read out of the framework rather than written down</b>, because the deployed service
    /// configures no Kestrel limits at all — so whatever a fresh <see cref="KestrelServerOptions"/>
    /// carries IS production's value, and a row asserting what a caller receives has to ask under it.
    /// </para>
    /// <para><b>Why any row would want it back.</b> <see cref="PlaygroundServer.ServerIdleTimeout"/>
    /// explains why the fixture nulls this: no clock but the client's should be able to end a
    /// request, and that is right for every row that posts a body and waits for an answer. It is
    /// wrong for one question only — what a caller who STOPS sending receives. Nothing else in the
    /// service drops such a caller, so with no rate in force a rung that reads the body it refused
    /// waits for the host to stop it: measured, an over-cap <c>Expect: 100-continue</c> post that
    /// withheld its body sat for the client's full ten-minute deadline and got nothing. Under the
    /// rate below the same post is answered, envelope and all, in about six seconds. <b>A rate is not
    /// a wall clock</b> — it drops a peer that has stopped talking and cannot mistake a slow caller
    /// for a dead one, which is the whole distinction RE-549 turns on.</para>
    /// </remarks>
    internal static readonly Action<IServiceCollection> DeployedRequestBodyDataRate =
        services => services.Configure<KestrelServerOptions>(
            options => options.Limits.MinRequestBodyDataRate =
                new KestrelServerOptions().Limits.MinRequestBodyDataRate);

    private const string Boundary = "rendlio-test-boundary";
    private const string Crlf = "\r\n";

    private PlaygroundServer? _server;

    private ConversionHarness(
        Func<StubSiteVerifyHandler> siteVerify,
        IUploadStore? uploadStore,
        IConvertJobQueue? jobQueue)
    {
        // Created here rather than handed in, so this object owns every disposable it holds.
        SiteVerify = siteVerify();
        Uploads = new InMemoryUploadStore();
        Queue = new RecordingConvertJobQueue();

        UploadStore = uploadStore ?? Uploads;
        JobQueue = jobQueue ?? Queue;
    }

    /// <summary>Cloudflare's endpoint, stubbed at the transport.</summary>
    internal StubSiteVerifyHandler SiteVerify { get; }

    /// <summary>The in-memory upload store — what step 10 wrote, unless a test substituted it.</summary>
    internal InMemoryUploadStore Uploads { get; }

    /// <summary>The in-memory queue — what step 11 sent, unless a test substituted it.</summary>
    internal RecordingConvertJobQueue Queue { get; }

    /// <summary>The running service.</summary>
    internal PlaygroundServer Server =>
        _server ?? throw new InvalidOperationException("the harness has not started");

    private IUploadStore UploadStore { get; }

    private IConvertJobQueue JobQueue { get; }

    /// <summary>Boots the service with the ladder's dependencies substituted.</summary>
    /// <param name="siteVerify">
    /// How the stubbed Cloudflare endpoint behaves, or null for one that answers success.
    /// </param>
    /// <param name="uploadStore">A different step 10 port — a failing one, for the 500 path.</param>
    /// <param name="jobQueue">A different step 11 port.</param>
    /// <param name="utcNow">The clock.</param>
    /// <param name="secret">The Turnstile secret, or null for a revision that has none.</param>
    /// <param name="also">Anything else the test wants registered — a rate-limit counter table.</param>
    /// <param name="storagePorts">
    /// Whether the ladder's step 10 and step 11 ports are registered at all. False is a revision with
    /// no storage account — the ladder then finds neither and answers <c>501 not_implemented</c>
    /// below rung 3, which is the local loop's ordinary state. No <c>PLAY_STORAGE_*</c> setting is
    /// involved either way: the harness composes those ports itself and this decides whether it does.
    /// </param>
    /// <param name="settings">Extra configuration entries, highest precedence.</param>
    /// <returns>The running harness.</returns>
    internal static async Task<ConversionHarness> StartAsync(
        Func<StubSiteVerifyHandler>? siteVerify = null,
        IUploadStore? uploadStore = null,
        IConvertJobQueue? jobQueue = null,
        string utcNow = DefaultClock,
        string? secret = TestSecret,
        Action<IServiceCollection>? also = null,
        bool storagePorts = true,
        params (string Key, string? Value)[] settings)
    {
        var harness = new ConversionHarness(
            siteVerify ?? StubSiteVerifyHandler.Passing,
            uploadStore,
            jobQueue);

        // The harness's own two settings first and the caller's last, merged rather than
        // concatenated: PlaygroundServer builds a dictionary from the pairs, so a test overriding
        // PLAY_ENABLED would otherwise be a duplicate-key failure at boot rather than an override.
        var configuration = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [PlaygroundSettings.EnabledKey] = "true",
            [TurnstileVerifier.SecretKeySetting] = secret,
        };

        foreach ((string key, string? value) in settings)
        {
            configuration[key] = value;
        }

        try
        {
            // No PLAY_STORAGE_* setting is supplied: the ports registered here are what the ladder
            // resolves, and the host's own registrations are all TryAdd.
            harness._server = await PlaygroundServer.StartAsync(
                null,
                services =>
                {
                    if (storagePorts)
                    {
                        services.AddSingleton(harness.UploadStore);
                        services.AddSingleton(harness.JobQueue);
                    }

                    services.AddSingleton<TimeProvider>(new TestClock(utcNow));

                    // The seam is the PRIMARY handler of the verifier's named client, so the shipped
                    // verifier — the form encoding, the endpoint, the reading of `success` — is what
                    // runs above it. Registered before the host's own AddHttpClient because both
                    // configure the same named options and the two accumulate.
                    services.AddHttpClient(TurnstileVerifier.HttpClientName)
                        .ConfigurePrimaryHttpMessageHandler(() => harness.SiteVerify);

                    also?.Invoke(services);
                },
                [.. configuration.Select(entry => (entry.Key, entry.Value))]);

            return harness;
        }
        catch
        {
            await harness.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>The four bytes FS-16 §3.1 step 7 requires, plus enough to look like a file.</summary>
    /// <param name="length">How long the file should be.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Workbook(int length = 512)
    {
        byte[] content = new byte[Math.Max(length, WorkbookSignatures.PrefixLength)];
        WorkbookSignatures.ZipMagic.CopyTo(content);

        // Deterministic filler rather than random: two runs of the same test send the same bytes.
        for (int i = WorkbookSignatures.ZipMagic.Length; i < content.Length; i++)
        {
            content[i] = (byte)(i % 251);
        }

        return content;
    }

    /// <summary>A file starting with the CFB header Excel wraps an encrypted workbook in.</summary>
    /// <param name="length">How long the file should be.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] EncryptedWorkbook(int length = 512)
    {
        byte[] content = new byte[Math.Max(length, WorkbookSignatures.PrefixLength)];
        WorkbookSignatures.CompoundFileMagic.CopyTo(content);
        return content;
    }

    /// <summary>Composes the FS-16 §3.1 multipart body.</summary>
    /// <param name="file">The <c>file</c> part's bytes, or null to omit the part entirely.</param>
    /// <param name="fileName">The filename the part declares, or null to declare none.</param>
    /// <param name="token">The <c>turnstileToken</c> field, or null to omit it.</param>
    /// <param name="options">The <c>options</c> field, or null to omit it.</param>
    /// <returns>The body and its content type.</returns>
    internal static MultipartBody Body(
        byte[]? file,
        string? fileName = "book.xlsx",
        string? token = Token,
        string? options = null)
    {
        using var body = new MemoryStream();

        if (file is not null)
        {
            string disposition = fileName is null
                ? $@"form-data; name=""{UploadForm.FileField}"""
                : $@"form-data; name=""{UploadForm.FileField}""; filename=""{fileName}""";

            WritePart(
                body,
                disposition + Crlf + "Content-Type: application/octet-stream",
                file);
        }

        if (token is not null)
        {
            WritePart(
                body,
                $@"form-data; name=""{UploadForm.TurnstileTokenField}""",
                Encoding.UTF8.GetBytes(token));
        }

        if (options is not null)
        {
            WritePart(
                body,
                $@"form-data; name=""{UploadForm.OptionsField}""",
                Encoding.UTF8.GetBytes(options));
        }

        Write(body, "--" + Boundary + "--" + Crlf);

        return new MultipartBody(body.ToArray(), "multipart/form-data; boundary=" + Boundary);
    }

    /// <summary>Posts a composed body to one of the two FS-16 POST ladders.</summary>
    /// <param name="body">The body.</param>
    /// <param name="address">The caller's address.</param>
    /// <param name="chunked">
    /// Whether to send the body with <c>Transfer-Encoding: chunked</c>, which declares no
    /// <c>Content-Length</c> at all — FS-16 §13's "lying Content-Length" case.
    /// </param>
    /// <param name="origin">A browser <c>Origin</c>, when the test is about CORS.</param>
    /// <param name="path">
    /// Which ladder to post to. <c>/v1/conversions</c> unless a test says otherwise — the parameter
    /// exists so the §3.4 suites can send BYTE-FOR-BYTE the same request to the other route, which is
    /// what "identical fields and identical validation ladder" has to mean to be testable.
    /// </param>
    /// <returns>The response. The caller owns it.</returns>
    internal Task<HttpResponseMessage> PostAsync(
        MultipartBody body,
        string address = Address,
        bool chunked = false,
        string? origin = null,
        string path = PlaygroundEndpoints.ConversionsPath) =>
        PostRawAsync(body.ContentType, body.Bytes, address, chunked, origin, path);

    /// <summary>Posts a valid FS-16 §3.1 request.</summary>
    /// <param name="options">The <c>options</c> field, or null to omit it.</param>
    /// <param name="address">The caller's address.</param>
    /// <param name="path">Which ladder to post to.</param>
    /// <returns>The response. The caller owns it.</returns>
    internal Task<HttpResponseMessage> PostValidAsync(
        string? options = null,
        string address = Address,
        string path = PlaygroundEndpoints.ConversionsPath) =>
        PostAsync(Body(Workbook(), options: options), address, path: path);

    /// <summary>Posts an arbitrary body, for the cases that are not a multipart form at all.</summary>
    /// <param name="contentType">The <c>Content-Type</c> to declare.</param>
    /// <param name="bytes">The body.</param>
    /// <param name="address">The caller's address.</param>
    /// <param name="chunked">Whether to send it chunked.</param>
    /// <param name="origin">A browser <c>Origin</c>.</param>
    /// <param name="path">Which ladder to post to.</param>
    /// <returns>The response. The caller owns it.</returns>
    internal async Task<HttpResponseMessage> PostRawAsync(
        string contentType,
        byte[] bytes,
        string address = Address,
        bool chunked = false,
        string? origin = null,
        string path = PlaygroundEndpoints.ConversionsPath)
    {
        using var content = new ByteArrayContent(bytes);
        content.Headers.TryAddWithoutValidation("Content-Type", contentType);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = content,
        };

        request.Headers.Add(PlaygroundSettings.DefaultClientIpHeader, address);
        request.Headers.TransferEncodingChunked = chunked;

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await Server.Client.SendAsync(request).ConfigureAwait(false);
    }

    /// <summary>
    /// Posts a body whose last bytes arrive later than <see cref="AutomaticDrainWindow"/> — a caller
    /// who is still sending when the server answers.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="address">The caller's address.</param>
    /// <param name="chunked">Whether to send it with <c>Transfer-Encoding: chunked</c>.</param>
    /// <param name="path">Which ladder to post to.</param>
    /// <returns>The response. The caller owns it.</returns>
    /// <remarks>
    /// <para><b>Every other request in these suites arrives instantly</b>, because
    /// <see cref="ByteArrayContent"/> over loopback hands the whole body over in one write — and that
    /// is what hid RE-549. A rung that answers before it has read the whole body keeps its answer
    /// only while the server finishes reading what it refused, and on a body that has already
    /// arrived there is nothing left to finish. This client is the ordinary case instead.</para>
    /// <para>The pause sits immediately before the body's last bytes —
    /// <see cref="TrailingTailContent"/> has why it is there and not spread across the body — and it
    /// is <see cref="AutomaticDrainWindow"/> times 2.4, which is the margin that constant's remarks
    /// measured. <b>Every row that posts through this is among the slowest in the assembly and
    /// deliberately so:</b> the defect they pin is a clock, the only way to reach a clock is to wait
    /// past it, and about twelve seconds apiece is what that costs. The cost is per row and stated
    /// that way on purpose, so adding one does not silently falsify a count written here.
    /// Shortening the margin does not make the rows faster, it makes them stop failing on a service
    /// that is broken.</para>
    /// </remarks>
    internal Task<HttpResponseMessage> PostSlowlyAsync(
        MultipartBody body,
        string address = Address,
        bool chunked = false,
        string path = PlaygroundEndpoints.ConversionsPath) =>
        PostRawSlowlyAsync(body.ContentType, body.Bytes, address, chunked, path);

    /// <summary>
    /// Posts an arbitrary slow body, for the cases that are not a multipart form at all —
    /// <see cref="PostSlowlyAsync"/> is to this what <see cref="PostAsync"/> is to
    /// <see cref="PostRawAsync"/>.
    /// </summary>
    /// <param name="contentType">The <c>Content-Type</c> to declare.</param>
    /// <param name="bytes">The body.</param>
    /// <param name="address">The caller's address.</param>
    /// <param name="chunked">Whether to send it with <c>Transfer-Encoding: chunked</c>.</param>
    /// <param name="path">Which ladder to post to.</param>
    /// <returns>The response. The caller owns it.</returns>
    /// <remarks>
    /// The step-4 rung needs this shape and no other: a request whose <c>Content-Type</c> carries no
    /// usable boundary is refused off that header alone, with the body untouched, so the only client
    /// that can see whether its <c>400</c> survives is one whose body is still arriving. Composing a
    /// <see cref="MultipartBody"/> whose content type is not multipart would say the opposite of
    /// what such a row means. The pause, where it sits and the multiplier it uses are
    /// <see cref="PostSlowlyAsync"/>'s remarks — this is the same client with the body's shape left
    /// to the caller, exactly as <see cref="PostRawAsync"/> is to <see cref="PostAsync"/>.
    /// </remarks>
    internal async Task<HttpResponseMessage> PostRawSlowlyAsync(
        string contentType,
        byte[] bytes,
        string address = Address,
        bool chunked = false,
        string path = PlaygroundEndpoints.ConversionsPath)
    {
        using var content = new TrailingTailContent(bytes, AutomaticDrainWindow * 2.4);
        content.Headers.TryAddWithoutValidation("Content-Type", contentType);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = content,
        };

        request.Headers.Add(PlaygroundSettings.DefaultClientIpHeader, address);
        request.Headers.TransferEncodingChunked = chunked;

        return await Server.Client.SendAsync(request).ConfigureAwait(false);
    }

    /// <summary>
    /// Posts a body the client holds back until the server asks for it — <c>Expect: 100-continue</c>
    /// — and reports whether it was ever asked.
    /// </summary>
    /// <param name="body">The body, which may never leave the client.</param>
    /// <param name="address">The caller's address.</param>
    /// <param name="path">Which ladder to post to.</param>
    /// <returns>The answer, and whether the body was sent. The caller owns the response.</returns>
    /// <remarks>
    /// <para><b>This is the only shape that can see the ORDER</b> in which a rung answers and drains.
    /// Over <see cref="Server"/>'s client the body is written before the response is read, so
    /// answer-then-drain and drain-then-answer both end with the same 413 in hand and differ only in
    /// when it arrived. A client that waits for <c>100 Continue</c> is the case where the difference
    /// is the caller's: Kestrel emits that <c>100</c> on the first read of the body and only while
    /// nothing of the response has been written, so a rung that answers first can never ask, and a
    /// rung that drains first always does. What the assertion reads is therefore not a duration.</para>
    /// <para><b>The <c>Expect</c> deadline is the client's, and it is lifted here on purpose.</b>
    /// <see cref="SocketsHttpHandler"/> waits one second for the <c>100</c> and then sends the body
    /// regardless, which on a loaded box is a race a row would lose while the service was perfectly
    /// correct. Raised to <see cref="PlaygroundServer.RequestTimeout"/>, the body moves only if the
    /// server asks for it — so the row is about the service and not about the scheduler.</para>
    /// <para><b>A caller of this method must start the harness with
    /// <see cref="DeployedRequestBodyDataRate"/>.</b> A withheld body means a caller who has stopped
    /// sending, and the fixture's null data rate means nothing ever drops one — measured, the request
    /// then sits for the client's full ten-minute deadline and returns nothing at all. That is a
    /// property of the fixture, not of the service, and the constant puts back the rate that settles
    /// it.</para>
    /// <para>Its own client, because that deadline is a handler setting and
    /// <see cref="PlaygroundServer.Client"/> is shared by every other row in the assembly.</para>
    /// </remarks>
    internal async Task<WithheldPost> PostWithheldAsync(
        MultipartBody body,
        string address = Address,
        string path = PlaygroundEndpoints.ConversionsPath)
    {
        using var handler = new SocketsHttpHandler
        {
            Expect100ContinueTimeout = PlaygroundServer.RequestTimeout,
        };

        using var client = new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = Server.Client.BaseAddress,
            Timeout = PlaygroundServer.RequestTimeout,
        };

        using var content = new WithheldContent(body.Bytes);
        content.Headers.TryAddWithoutValidation("Content-Type", body.ContentType);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = content,
        };

        request.Headers.Add(PlaygroundSettings.DefaultClientIpHeader, address);
        request.Headers.ExpectContinue = true;

        HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);

        return new WithheldPost(response, content.BodyWasSent);
    }

    /// <summary>Stops the server and releases the stubbed transport.</summary>
    /// <returns>A task that completes once both are gone.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            await _server.DisposeAsync().ConfigureAwait(false);
        }

        SiteVerify.Dispose();
    }

    private static void WritePart(MemoryStream body, string headers, byte[] content)
    {
        Write(body, "--" + Boundary + Crlf);
        Write(body, "Content-Disposition: " + headers + Crlf + Crlf);
        body.Write(content, 0, content.Length);
        Write(body, Crlf);
    }

    private static void Write(MemoryStream body, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        body.Write(bytes, 0, bytes.Length);
    }

    /// <summary>A body whose last few bytes arrive a long time after the rest of it.</summary>
    /// <remarks>
    /// <para><b>The tail is the whole point, and it is why the shape is this and not "send slowly in
    /// twenty pieces".</b> Both halves of step 2 refuse at a different moment — the header half
    /// before any byte is read, the stream half once the cap is read — so a pause spread evenly over
    /// the body lands before the refusal in one case and before it in the other, and only reproduces
    /// the defect on the header half. A pause immediately before the LAST bytes lands after the
    /// refusal on both, which is the position a slow caller's tail is always in. It is also the
    /// cheapest shape: one pause, not twenty.</para>
    /// <para><see cref="TryComputeLength"/> answers, so the request carries an honest
    /// <c>Content-Length</c> — the header half of step 2. A caller wanting the other half asks for
    /// <c>Transfer-Encoding: chunked</c>, and this content is indifferent to which.</para>
    /// <para>Hand-written rather than a package, for the reason the fakes beside it give: this lane
    /// may reference only packages already pinned (apps/README.md, "Dependencies").</para>
    /// </remarks>
    private sealed class TrailingTailContent : HttpContent
    {
        /// <summary>How much of the body is held back for after the pause.</summary>
        /// <remarks>
        /// Small enough that its arrival cannot be mistaken for the body still streaming, and larger
        /// than one byte so that it survives whatever a socket does with a single-byte write.
        /// </remarks>
        private const int TailBytes = 64;

        private readonly byte[] _bytes;
        private readonly TimeSpan _pause;

        internal TrailingTailContent(byte[] bytes, TimeSpan pause)
        {
            _bytes = bytes;
            _pause = pause;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            int head = Math.Max(_bytes.Length - TailBytes, 0);

            await stream.WriteAsync(_bytes.AsMemory(0, head)).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);

            await Task.Delay(_pause).ConfigureAwait(false);

            await stream.WriteAsync(_bytes.AsMemory(head)).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _bytes.Length;
            return true;
        }
    }

    /// <summary>A body that records whether it was ever asked for, and goes nowhere until it is.</summary>
    /// <remarks>
    /// <para><b>The flag is the assertion</b>, and it is set before the first byte moves rather than
    /// after the last: a write that begins and then fails against a connection the server has
    /// already abandoned still means the server asked, which is the thing under test.</para>
    /// <para><see cref="TryComputeLength"/> answers, so the request carries an honest
    /// <c>Content-Length</c> — without one there is nothing for step 2's header half to refuse and
    /// the row would be about a different rung.</para>
    /// </remarks>
    private sealed class WithheldContent : HttpContent
    {
        private readonly byte[] _bytes;

        internal WithheldContent(byte[] bytes)
        {
            _bytes = bytes;
        }

        /// <summary>Whether the server asked for the body — i.e. read what it had already refused.</summary>
        internal bool BodyWasSent { get; private set; }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            BodyWasSent = true;

            await stream.WriteAsync(_bytes).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _bytes.Length;
            return true;
        }
    }
}
