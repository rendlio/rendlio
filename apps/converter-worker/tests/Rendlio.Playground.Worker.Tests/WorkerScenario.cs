using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Outputs;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// Builds FS-16 §4 message bodies, so a row that varies one field varies exactly that field.
/// </summary>
internal static class JobMessages
{
    /// <summary>The job id every row uses unless it needs a second one.</summary>
    /// <remarks>FS-16 §4's own example value, so the fixture and the FS read the same.</remarks>
    internal const string JobId = "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f";

    /// <summary>The <c>enqueuedUtc</c> of FS-16 §4's example.</summary>
    internal const string EnqueuedUtc = "2026-08-19T09:15:00Z";

    /// <summary>Where the API puts the upload (FS-16 §3.1). Always <c>in.xlsx</c>.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>The blob path.</returns>
    internal static string InputBlob(string jobId) => $"uploads/{jobId}/in.xlsx";

    /// <summary>The FS-16 §4 message, with every field at its example value unless overridden.</summary>
    /// <param name="jobId">The job id.</param>
    /// <param name="mode"><c>convert</c> or <c>diagnose</c> — or anything else, for the refusal rows.</param>
    /// <param name="pdfa">Whether to ask for PDF/A.</param>
    /// <param name="email">The submitter's address, or <see langword="null"/>.</param>
    /// <param name="schemaVersion">The wire version.</param>
    /// <param name="inputBlob">The input path; defaults to <see cref="InputBlob(string)"/>.</param>
    /// <param name="enqueuedUtc">The enqueue instant.</param>
    /// <param name="corpusOptIn">The URS COR-03/PLAY-22 checkbox (FS-16 §3.1). Default off, as it is.</param>
    /// <returns>The JSON body, as the queue adapter would hand it over: decoded, not base64.</returns>
    internal static string Body(
        string jobId = JobId,
        string mode = "convert",
        bool pdfa = false,
        string? email = null,
        int schemaVersion = 1,
        string? inputBlob = null,
        string enqueuedUtc = EnqueuedUtc,
        bool corpusOptIn = false)
    {
        string emailJson = email is null
            ? "null"
            : JsonSerializer.Serialize(email);

        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {
              "schemaVersion": {{schemaVersion}},
              "jobId": {{JsonSerializer.Serialize(jobId)}},
              "mode": {{JsonSerializer.Serialize(mode)}},
              "inputBlob": {{JsonSerializer.Serialize(inputBlob ?? InputBlob(jobId))}},
              "options": {
                "pdfa": {{(pdfa ? "true" : "false")}},
                "email": {{emailJson}},
                "marketingOptIn": false,
                "corpusOptIn": {{(corpusOptIn ? "true" : "false")}}
              },
              "enqueuedUtc": {{JsonSerializer.Serialize(enqueuedUtc)}}
            }
            """);
    }
}

/// <summary>
/// One worker, wired over the in-memory ports and the real stub binary, in its own scratch directory.
/// </summary>
/// <remarks>
/// <para>The <see cref="JobRunner"/> under test is the real one — the only substitutions are the two
/// storage ports (<see cref="InMemoryJobQueue"/>, <see cref="InMemoryBlobStore"/>), which is exactly
/// the seam B2-04b fills with Azure clients, and the diagnostics recorders. The child process is a
/// real process running a real binary, because the FS-16 §5 step 4 mapping is only meaningfully tested
/// against something that really exits 3.</para>
/// <para>Per-test scratch directory, not per-suite: the FS-16 §5 step 9 assertion ("<c>/tmp/{jobId}</c>
/// deleted in a <c>finally</c>") is only meaningful if nothing else could have written or removed that
/// path, and xUnit runs classes in parallel.</para>
/// </remarks>
internal sealed class WorkerScenario : IDisposable
{
    private readonly ILoggerFactory _loggerFactory;

    private WorkerScenario(
        string workRoot,
        WorkerSettings settings,
        InMemoryJobQueue queue,
        InMemoryBlobStore blobs,
        InMemoryEmailQueue emails,
        InMemoryCorpusInbox corpus,
        RecordingMetrics metrics,
        RecordingOpsAlerter alerts,
        RecordingLoggerProvider logs,
        StubTimeProvider clock,
        ILoggerFactory loggerFactory,
        JobRunner runner)
    {
        WorkRoot = workRoot;
        Settings = settings;
        Queue = queue;
        Blobs = blobs;
        Emails = emails;
        Corpus = corpus;
        Metrics = metrics;
        Alerts = alerts;
        Logs = logs;
        Clock = clock;
        _loggerFactory = loggerFactory;
        Runner = runner;
    }

    /// <summary>The scratch directory standing in for the container's <c>/tmp</c> tmpfs.</summary>
    internal string WorkRoot { get; }

    /// <summary>The settings this scenario runs under.</summary>
    internal WorkerSettings Settings { get; }

    /// <summary>The FS-16 §4 queue.</summary>
    internal InMemoryJobQueue Queue { get; }

    /// <summary>The blob store — inputs in, status documents and step 6 artefacts out.</summary>
    internal InMemoryBlobStore Blobs { get; }

    /// <summary>The FS-16 §7 <c>emails</c> queue step 8 produces onto.</summary>
    internal InMemoryEmailQueue Emails { get; }

    /// <summary>The FS-16 §3.1 corpus inbox.</summary>
    internal InMemoryCorpusInbox Corpus { get; }

    /// <summary>Every metric the run emitted.</summary>
    internal RecordingMetrics Metrics { get; }

    /// <summary>Every ops alert the run raised.</summary>
    internal RecordingOpsAlerter Alerts { get; }

    /// <summary>Every log line the run wrote.</summary>
    internal RecordingLoggerProvider Logs { get; }

    /// <summary>The clock the status documents are stamped from.</summary>
    internal StubTimeProvider Clock { get; }

    /// <summary>The worker contract under test.</summary>
    internal JobRunner Runner { get; }

    /// <summary>
    /// Every invocation the runner made, when the scenario was created with
    /// <c>recordInvocations</c>; otherwise <see langword="null"/>.
    /// </summary>
    internal RecordingCliRunner? Invocations { get; private init; }

    /// <summary>
    /// Every FS-16 §5 step 5 invocation, when the scenario was created with both
    /// <c>recordInvocations</c> and <c>publish</c>; otherwise <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// A second recorder rather than one shared list, because the two runs are held to different
    /// deadlines and therefore are two <see cref="CliRunner"/> instances — see
    /// <see cref="WorkerSettings.ThumbnailHardKill"/>.
    /// </remarks>
    internal RecordingCliRunner? ThumbnailInvocations { get; private init; }

    /// <summary>Creates a scenario.</summary>
    /// <param name="name">A name unique within the suite; it becomes the scratch directory's.</param>
    /// <param name="environment">
    /// The child environment, from <see cref="StubCli.WithHooks"/> when the row needs a hook. Null
    /// gives the worker's own scrubbed block, which is what the deployed service uses.
    /// </param>
    /// <param name="hardKill">The FS-16 §5 step 3 backstop.</param>
    /// <param name="cliTimeout">The CLI's <c>--timeout</c>; CONFORMANCE.md row T9 shortens it.</param>
    /// <param name="poisonDequeues">The FS-16 §4 threshold.</param>
    /// <param name="now">The instant the clock starts at.</param>
    /// <param name="outputs">
    /// Steps 5, 6's artefacts, 8 and the §3.1 corpus copy. <see cref="NoJobOutputs"/> unless a row needs
    /// to see what the seam is handed, or needs a non-zero thumbnail count to flow into the <c>done</c>
    /// document. Pass <paramref name="publish"/> instead to get the real one.
    /// </param>
    /// <param name="publish">
    /// Wires the real <see cref="JobOutputs"/> — what the host registers — over
    /// <see cref="Emails"/>, <see cref="Corpus"/> and <see cref="Blobs"/>. Opt-in rather than the
    /// default because it starts a SECOND child process per convert job for the step 5 thumbnails, and
    /// the rows that are about steps 1–4 and 9 should not pay for one they do not assert on.
    /// </param>
    /// <param name="thumbnailPages"><c>PLAY_THUMB_PAGES</c>; the FS-16 <c>1-3</c> when omitted.</param>
    /// <param name="thumbnailDpi"><c>PLAY_THUMB_DPI</c>; the FS-16 96 when omitted.</param>
    /// <param name="corpusInboxEnabled"><c>PLAY_CORPUS_INBOX_ENABLED</c> (B2-OPEN-1).</param>
    /// <param name="corpusCopyFailed"><c>PLAY_CORPUS_COPY_FAILED</c> (B2-OPEN-1).</param>
    /// <param name="convertCli">
    /// <c>PLAY_CLI_CONVERT</c>. The stub unless a row is pinning WHICH of the two settings a mode
    /// reads — with both at the same binary, an inverted mapping is invisible.
    /// </param>
    /// <param name="diagnoseCli"><c>PLAY_CLI_DIAGNOSE</c>. Same, from the other side.</param>
    /// <param name="recordInvocations">
    /// Wraps the real <see cref="CliRunner"/> in <see cref="RecordingCliRunner"/>, so a row can read the
    /// argument vector the RUNNER built while the child process still runs for real. Exposed on
    /// <see cref="Invocations"/>.
    /// </param>
    /// <returns>The scenario, to be disposed by the caller.</returns>
    internal static WorkerScenario Create(
        string name,
        IReadOnlyDictionary<string, string>? environment = null,
        TimeSpan? hardKill = null,
        TimeSpan? cliTimeout = null,
        int? poisonDequeues = null,
        string now = "2026-08-19T09:15:30Z",
        IJobOutputs? outputs = null,
        string? convertCli = null,
        string? diagnoseCli = null,
        bool recordInvocations = false,
        bool publish = false,
        string? thumbnailPages = null,
        int? thumbnailDpi = null,
        bool corpusInboxEnabled = false,
        bool corpusCopyFailed = false)
    {
        ArgumentNullException.ThrowIfNull(name);

        // The process id keeps two concurrent `dotnet test` runs on one machine apart without a clock
        // or a random source; the name keeps concurrent rows in one run apart.
        string workRoot = Path.Combine(
            Path.GetTempPath(),
            "rendlio-worker-tests",
            string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{name}"));

        if (Directory.Exists(workRoot))
        {
            Directory.Delete(workRoot, recursive: true);
        }

        Directory.CreateDirectory(workRoot);

        var settings = new WorkerSettings(
            convertCli ?? StubCli.Path,
            diagnoseCli ?? StubCli.Path,
            WorkerSettings.DefaultConversionsQueue,
            workRoot,
            poisonDequeues ?? WorkerSettings.DefaultPoisonDequeues,
            hardKill ?? TimeSpan.FromSeconds(30),
            cliTimeout,
            WorkerSettings.DefaultEmailsQueue,
            thumbnailPages,
            thumbnailDpi,
            corpusInboxEnabled,
            corpusCopyFailed);

        var logs = new RecordingLoggerProvider();
        ILoggerFactory loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddProvider(logs);
        });

        var queue = new InMemoryJobQueue();
        var blobs = new InMemoryBlobStore();
        var emails = new InMemoryEmailQueue();
        var corpus = new InMemoryCorpusInbox();
        var metrics = new RecordingMetrics();
        var alerts = new RecordingOpsAlerter();
        var clock = new StubTimeProvider(now);

        var cli = new CliRunner(settings.HardKill, environment);
        RecordingCliRunner? invocations = recordInvocations ? new RecordingCliRunner(cli) : null;

        // The step 5 child gets its own runner, held to the same budget WorkerHost gives it — and the
        // same `environment`, so a row that needs a stub hook on the thumbnail run can set one.
        RecordingCliRunner? thumbnailInvocations = null;
        IJobOutputs publisher;
        if (outputs is not null)
        {
            publisher = outputs;
        }
        else if (publish)
        {
            ICliRunner thumbnailCli = new CliRunner(settings.ThumbnailHardKill, environment);
            thumbnailInvocations = recordInvocations ? new RecordingCliRunner(thumbnailCli) : null;

            publisher = new JobOutputs(
                settings,
                thumbnailInvocations ?? thumbnailCli,
                blobs,
                emails,
                corpus,
                loggerFactory.CreateLogger<JobOutputs>());
        }
        else
        {
            publisher = new NoJobOutputs();
        }

        var runner = new JobRunner(
            settings,
            queue,
            blobs,
            invocations ?? (ICliRunner)cli,
            publisher,
            metrics,
            alerts,
            clock,
            loggerFactory.CreateLogger<JobRunner>());

        return new WorkerScenario(
            workRoot,
            settings,
            queue,
            blobs,
            emails,
            corpus,
            metrics,
            alerts,
            logs,
            clock,
            loggerFactory,
            runner)
        {
            Invocations = invocations,
            ThumbnailInvocations = thumbnailInvocations,
        };
    }

    /// <summary>Puts a workbook where a message's <c>inputBlob</c> will find it.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="content">The bytes; <see cref="StubCli.ValidWorkbook"/> unless the row wants otherwise.</param>
    internal void PutInput(string jobId, byte[]? content = null) =>
        Blobs.Put(JobMessages.InputBlob(jobId), content ?? StubCli.ValidWorkbook());

    /// <summary>Enqueues a body and runs it through the FS-16 §5 contract.</summary>
    /// <param name="body">The message body.</param>
    /// <param name="dequeueCount">FS-16 §4's <c>dequeueCount</c>.</param>
    /// <returns>A task that completes when the message has been retired or left for redelivery.</returns>
    internal async Task RunAsync(string body, long dequeueCount = 1)
    {
        Storage.QueueMessageLease lease = Queue.Enqueue(body, dequeueCount);
        Storage.QueueMessageLease? received = await Queue.ReceiveAsync(CancellationToken.None)
            .ConfigureAwait(false);

        received.ShouldBe(lease);
        await Runner.RunAsync(received!, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>The latest <c>results/{jobId}/status.json</c>, parsed.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>The document's root element.</returns>
    internal JsonElement Status(string jobId = JobMessages.JobId)
    {
        string? document = Blobs.Read(JobStatus.BlobPath(jobId));
        document.ShouldNotBeNull($"nothing was written to {JobStatus.BlobPath(jobId)}");
        return JsonDocument.Parse(document).RootElement.Clone();
    }

    /// <summary>The per-job working directory FS-16 §5 step 9 deletes.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>The path, whether or not it exists.</returns>
    internal string JobDirectory(string jobId = JobMessages.JobId) => Path.Combine(WorkRoot, jobId);

    /// <inheritdoc/>
    public void Dispose()
    {
        _loggerFactory.Dispose();

        try
        {
            if (Directory.Exists(WorkRoot))
            {
                Directory.Delete(WorkRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not worth failing a green row over; the next run of the
            // same row deletes it in Create above.
        }
    }
}
