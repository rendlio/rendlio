namespace Rendlio.Cli;

/// <summary>
/// A read-only view over a stream somebody else owns: every read reaches the inner stream, and
/// disposing this leaves it open.
/// </summary>
/// <remarks>
/// <para>
/// One caller and one reason: <c>WorkbookConversion.For</c>'s second argument opens the input's raw
/// bytes for FS-07 §8.2's document id and is documented as disposed by the pipeline, while FS-10
/// §2's staging file has exactly one handle for the life of the run — that is what lets
/// <see cref="FileOptions.DeleteOnClose"/> own its deletion, and closing it inside PARSE would
/// delete the input while the run was still going. So the pipeline is handed a view it may dispose
/// and <see cref="StdinStaging"/> keeps the handle.
/// </para>
/// <para>
/// <b>Read-only, and not merely by convention.</b> Writing through a borrowed view would move the
/// position of a stream whose owner is mid-run, so the write members refuse rather than forward.
/// Seeking does forward: FS-07 §8.2 hashes from the first byte and
/// <see cref="StdinStaging.Rewound"/> is what puts it there.
/// </para>
/// </remarks>
/// <param name="inner">The stream to read through. Never disposed here.</param>
internal sealed class BorrowedStream(Stream inner) : Stream
{
    /// <inheritdoc/>
    public override bool CanRead => inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => inner.CanSeek;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => inner.Length;

    /// <inheritdoc/>
    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer) => inner.Read(buffer);

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    /// <summary>Nothing to flush: this view writes nothing.</summary>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">Always — a borrowed view is read-only.</exception>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">Always — a borrowed view is read-only.</exception>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
