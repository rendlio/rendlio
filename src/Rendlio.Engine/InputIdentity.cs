using System.Security.Cryptography;
using Rendlio.Report;

namespace Rendlio.Engine;

/// <summary>
/// The FS-09 §2 <c>input</c> block of a run, taken by the host before the run begins: a file named by its
/// path, or a pipe or stream that is copied while it is read.
/// </summary>
/// <remarks>
/// Every host that starts a run asks here, so that one workbook has one identity however it arrived. The
/// reading comes before the governor of the run exists, so it has the two bounds it can have without one:
/// it stops one byte past the FS-12 §5 size limit, which is enough for the run to refuse the input by its
/// size, and it asks the host's token at every piece.
/// </remarks>
public static class InputIdentity
{
    /// <summary>How much is read at a time — the framework's own <c>Stream.CopyTo</c> default.</summary>
    private const int PieceBytes = 81_920;

    /// <summary>The identity of a file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="largest">The size limit of the run, in bytes.</param>
    /// <param name="cancellationToken">The host's cancellation.</param>
    /// <returns>
    /// Its name, its size and the SHA-256 of its bytes. The name and never the path, which would put the
    /// caller's folders into the report. The size is the file's own, which costs no reading; the digest of
    /// a file above the limit is that of the bytes up to one past it.
    /// </returns>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="UnauthorizedAccessException">This account may not read it.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static InputInfo OfFile(string path, long largest, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var file = new FileInfo(path);
        using FileStream bytes = file.OpenRead();
        return Read(bytes, largest, copy: null, cancellationToken) with
        {
            // The open file's, because the entry in the folder can be a link, which has a length of its own.
            SizeBytes = bytes.CanSeek ? bytes.Length : file.Length,
            FileName = file.Name,
        };
    }

    /// <summary>The identity of a stream, which is copied while it is read.</summary>
    /// <param name="input">The stream, read from where it stands. The caller keeps it.</param>
    /// <param name="largest">The size limit of the run, in bytes.</param>
    /// <param name="copy">Where the bytes go: what the run reads.</param>
    /// <param name="cancellationToken">The host's cancellation.</param>
    /// <returns>
    /// The size and the SHA-256 of what was copied, at most one byte past the limit (FS-10 OPEN-17), and no
    /// name, because a stream has none.
    /// </returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static InputInfo OfStream(
        Stream input, long largest, Stream copy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(copy);
        return Read(input, largest, copy, cancellationToken);
    }

    private static InputInfo Read(Stream input, long largest, Stream? copy, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(largest);

        // Saturating: FS-12 §5 admits any positive value within the row's type, so a run configured with
        // long.MaxValue must not wrap round to a negative stop.
        long stop = largest == long.MaxValue ? long.MaxValue : largest + 1;

        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] piece = new byte[PieceBytes];
        long count = 0;

        while (count < stop)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int read = input.Read(piece, 0, (int)Math.Min(piece.Length, stop - count));
            if (read == 0)
            {
                break;
            }

            digest.AppendData(piece, 0, read);
            copy?.Write(piece, 0, read);
            count += read;
        }

        // Convert.ToHexStringLower is not in .NET 8, which this assembly is built for too (FS-00 §5).
        return new InputInfo(
            Convert.ToHexString(digest.GetCurrentHash()).ToLowerInvariant(), count, FileName: null);
    }
}
