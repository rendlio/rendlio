using System.Text;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// The two FS-16 §6 containers as two dictionaries, so a fixture row states the storage a job is in
/// rather than arranging for it.
/// </summary>
/// <remarks>
/// It also counts its reads. Two of this suite's assertions are about the reads themselves and not
/// about the body: that a job with a record costs ONE round trip (the record governs, so the upload
/// is not consulted), and that an unknown job and an expired one cost the SAME two — which is what
/// makes FS-16 §3.2's "expiry looks identical to unknown" true of the timing as well as of the body.
/// </remarks>
internal sealed class InMemoryJobStore : IJobStore
{
    private readonly Dictionary<string, byte[]> _records = new(StringComparer.Ordinal);
    private readonly HashSet<string> _uploads = new(StringComparer.Ordinal);

    /// <summary>How many times <see cref="ReadStatusAsync"/> has been called.</summary>
    internal int StatusReads { get; private set; }

    /// <summary>How many times <see cref="UploadExistsAsync"/> has been called.</summary>
    internal int UploadReads { get; private set; }

    /// <summary>Puts <c>uploads/{jobId}/in.xlsx</c> there — the job was accepted.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>This store, for chaining.</returns>
    internal InMemoryJobStore WithUpload(string jobId)
    {
        _uploads.Add(jobId);
        return this;
    }

    /// <summary>Puts <c>results/{jobId}/status.json</c> there, verbatim.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="json">The record's text, exactly as the worker would have written it.</param>
    /// <returns>This store, for chaining.</returns>
    internal InMemoryJobStore WithRecord(string jobId, string json)
    {
        _records[jobId] = Encoding.UTF8.GetBytes(json);
        return this;
    }

    /// <inheritdoc />
    public ValueTask<byte[]?> ReadStatusAsync(string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        cancellationToken.ThrowIfCancellationRequested();

        StatusReads++;
        return ValueTask.FromResult(_records.TryGetValue(jobId, out byte[]? json) ? json : null);
    }

    /// <inheritdoc />
    public ValueTask<bool> UploadExistsAsync(string jobId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        cancellationToken.ThrowIfCancellationRequested();

        UploadReads++;
        return ValueTask.FromResult(_uploads.Contains(jobId));
    }
}
