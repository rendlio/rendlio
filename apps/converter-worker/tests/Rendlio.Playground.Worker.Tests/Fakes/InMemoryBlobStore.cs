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

    /// <summary>Every write, in order, as UTF-8 text.</summary>
    internal IReadOnlyList<(string Path, string Content)> Writes => _writes;

    /// <summary>Every download, in order. The destination is what FS-16 §5 step 2 pins.</summary>
    internal IReadOnlyList<(string BlobPath, string DestinationPath)> Downloads => _downloads;

    /// <summary>Set to have <see cref="DownloadAsync"/> throw.</summary>
    internal Exception? FailDownload { get; set; }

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
        return Task.CompletedTask;
    }
}
