using System.Text;
using Rendlio.Playground.Worker.Storage;

namespace Rendlio.Playground.Worker.Tests.Fakes;

/// <summary>
/// An <see cref="IJobBlobStore"/> backed by a dictionary.
/// </summary>
/// <remarks>
/// Keeps every write in order, because the FS-16 §5 contract is as much about sequence as content:
/// step 1 writes <c>running</c> and step 6 overwrites it with the terminal document, and a worker that
/// wrote only the second one would look correct in a final-state assertion.
/// </remarks>
internal sealed class InMemoryBlobStore : IJobBlobStore
{
    private readonly Dictionary<string, byte[]> _uploads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _stored = new(StringComparer.Ordinal);
    private readonly List<(string Path, string Content)> _writes = [];
    private readonly List<(string BlobPath, string DestinationPath)> _downloads = [];
    private readonly List<(string BlobPath, byte[] Content)> _uploaded = [];
    private readonly List<string> _operations = [];

    /// <summary>Every write, in order, as UTF-8 text.</summary>
    internal IReadOnlyList<(string Path, string Content)> Writes => _writes;

    /// <summary>Every download, in order. The destination is what FS-16 §5 step 2 pins.</summary>
    internal IReadOnlyList<(string BlobPath, string DestinationPath)> Downloads => _downloads;

    /// <summary>Every artefact upload, in order — FS-16 §5 step 6.</summary>
    /// <remarks>
    /// Kept separately from <see cref="Writes"/> because the two are different halves of step 6 and the
    /// order between them is a contract: the artefacts go up before the terminal <c>status.json</c>.
    /// </remarks>
    internal IReadOnlyList<(string BlobPath, byte[] Content)> Uploads => _uploaded;

    /// <summary>
    /// Every call this store received, in order, as <c>{verb} {path}</c>.
    /// </summary>
    /// <remarks>
    /// The one list that spans <see cref="Writes"/> and <see cref="Uploads"/>, because FS-16 §5's order
    /// is itself a contract: step 6's artefacts go up <em>before</em> the terminal <c>status.json</c>, so
    /// a <c>done</c> document is never visible to a poller ahead of the document it describes. Two
    /// separate lists cannot state that.
    /// </remarks>
    internal IReadOnlyList<string> Operations => _operations;

    /// <summary>Set to have <see cref="DownloadAsync"/> throw.</summary>
    internal Exception? FailDownload { get; set; }

    /// <summary>Set to have <see cref="UploadAsync"/> throw.</summary>
    internal Exception? FailUpload { get; set; }

    /// <summary>Puts a blob where <see cref="DownloadAsync"/> will find it.</summary>
    /// <param name="blobPath">The path a message's <c>inputBlob</c> will name.</param>
    /// <param name="content">The bytes.</param>
    internal void Put(string blobPath, byte[] content) => _stored[blobPath] = content;

    /// <summary>The latest content written to a path, or <see langword="null"/>.</summary>
    /// <param name="blobPath">The path.</param>
    /// <returns>The document as UTF-8 text.</returns>
    internal string? Read(string blobPath) =>
        _uploads.TryGetValue(blobPath, out byte[]? content) ? Encoding.UTF8.GetString(content) : null;

    /// <inheritdoc />
    public async Task DownloadAsync(string blobPath, string destinationPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blobPath);
        ArgumentNullException.ThrowIfNull(destinationPath);

        cancellationToken.ThrowIfCancellationRequested();
        _downloads.Add((blobPath, destinationPath));

        if (FailDownload is { } failure)
        {
            throw failure;
        }

        if (!_stored.TryGetValue(blobPath, out byte[]? content))
        {
            // What a real blob client does for a missing blob: it fails the job rather than handing
            // back an empty file the CLI would then report as invalid input.
            throw new FileNotFoundException("no such blob", blobPath);
        }

        await File.WriteAllBytesAsync(destinationPath, content, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task WriteAsync(string blobPath, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blobPath);

        cancellationToken.ThrowIfCancellationRequested();

        byte[] bytes = content.ToArray();
        _uploads[blobPath] = bytes;
        _writes.Add((blobPath, Encoding.UTF8.GetString(bytes)));
        _operations.Add($"write {blobPath}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task UploadAsync(string blobPath, string sourcePath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blobPath);
        ArgumentNullException.ThrowIfNull(sourcePath);

        cancellationToken.ThrowIfCancellationRequested();

        if (FailUpload is { } failure)
        {
            throw failure;
        }

        // Read here rather than recorded as a path: the working directory is deleted in step 9's
        // `finally` immediately afterwards, so a fake that kept the path would be asserting about a file
        // that no longer exists — the same trap RecordingJobOutputs documents.
        byte[] bytes = await File.ReadAllBytesAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        _uploads[blobPath] = bytes;
        _uploaded.Add((blobPath, bytes));
        _operations.Add($"upload {blobPath}");
    }
}

/// <summary>An <see cref="ICorpusInbox"/> that keeps every copy, as bytes.</summary>
/// <remarks>
/// A second store and not a flag on <see cref="InMemoryBlobStore"/>, exactly as in production: a fake
/// that could not tell the two containers apart would make "nothing reaches the corpus unless the
/// submitter opted in" unassertable.
/// </remarks>
internal sealed class InMemoryCorpusInbox : ICorpusInbox
{
    private readonly List<(string BlobPath, byte[] Content)> _copies = [];

    /// <summary>Every copy, in order.</summary>
    internal IReadOnlyList<(string BlobPath, byte[] Content)> Copies => _copies;

    /// <summary>Set to have <see cref="CopyAsync"/> throw.</summary>
    internal Exception? FailCopy { get; set; }

    /// <inheritdoc />
    public async Task CopyAsync(string blobPath, string sourcePath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(blobPath);
        ArgumentNullException.ThrowIfNull(sourcePath);

        cancellationToken.ThrowIfCancellationRequested();

        if (FailCopy is { } failure)
        {
            throw failure;
        }

        byte[] bytes = await File.ReadAllBytesAsync(sourcePath, cancellationToken).ConfigureAwait(false);
        _copies.Add((blobPath, bytes));
    }
}

/// <summary>An <see cref="IEmailQueue"/> that keeps every FS-16 §7 message body.</summary>
internal sealed class InMemoryEmailQueue : IEmailQueue
{
    private readonly List<string> _sent = [];

    /// <summary>Every message enqueued, in order, as the JSON text the adapter would base64.</summary>
    internal IReadOnlyList<string> Sent => _sent;

    /// <summary>Set to have <see cref="SendAsync"/> throw.</summary>
    internal Exception? FailSend { get; set; }

    /// <summary>
    /// Run at the moment of the enqueue, so a row can observe the world as step 8 found it.
    /// </summary>
    /// <remarks>
    /// The only way to assert an order that spans two stores: "the e-mail was enqueued after the
    /// terminal status document" is a fact about a blob and a queue message, and neither list has the
    /// other's timeline.
    /// </remarks>
    internal Action? BeforeSend { get; set; }

    /// <inheritdoc />
    public Task SendAsync(string body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);

        cancellationToken.ThrowIfCancellationRequested();
        BeforeSend?.Invoke();

        if (FailSend is { } failure)
        {
            throw failure;
        }

        _sent.Add(body);
        return Task.CompletedTask;
    }
}
