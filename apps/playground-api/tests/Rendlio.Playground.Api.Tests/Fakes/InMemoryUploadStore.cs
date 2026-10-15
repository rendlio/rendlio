using Rendlio.Playground.Api.Conversions;

namespace Rendlio.Playground.Api.Tests.Fakes;

/// <summary>
/// The FS-16 §3.1 step 10 upload port, in memory: what was written, under which job identifier.
/// </summary>
/// <remarks>
/// The point of the fake is what it CANNOT record. The port takes a job identifier and bytes, so
/// there is no filename, no content type of the caller's choosing and no metadata for a test to
/// find — which is how "the original filename is NOT persisted anywhere" is checkable rather than
/// merely asserted about a diff.
/// </remarks>
internal sealed class InMemoryUploadStore : IUploadStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, byte[]> _blobs = new(StringComparer.Ordinal);

    /// <summary>How many uploads have been written.</summary>
    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _blobs.Count;
            }
        }
    }

    /// <summary>The job identifiers written, in no particular order.</summary>
    internal IReadOnlyCollection<string> JobIds
    {
        get
        {
            lock (_gate)
            {
                return [.. _blobs.Keys];
            }
        }
    }

    /// <summary>What was written for a job, or null when nothing was.</summary>
    /// <param name="jobId">The job identifier.</param>
    /// <returns>The bytes.</returns>
    internal byte[]? Content(string jobId)
    {
        lock (_gate)
        {
            return _blobs.TryGetValue(jobId, out byte[]? content) ? content : null;
        }
    }

    /// <inheritdoc />
    public ValueTask UploadAsync(string jobId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        // Guarded exactly as the Azure adapter guards it: a caller that would pass a blank job
        // identifier to the deployed shape must not find that out only in production.
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            _blobs[jobId] = content.ToArray();
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>An upload store whose every write fails, for the step 10 failure path.</summary>
internal sealed class FailingUploadStore : IUploadStore
{
    /// <inheritdoc />
    public ValueTask UploadAsync(string jobId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        throw new InvalidOperationException("the uploads container could not be reached");
    }
}
