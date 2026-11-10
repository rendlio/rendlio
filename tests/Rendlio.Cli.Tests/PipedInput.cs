namespace Rendlio.Cli.Tests;

/// <summary>
/// Standard input in the shape the operating system actually hands it over: forward-only, with no
/// length to ask for, and delivering as many bytes per read as it feels like.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="MemoryStream"/> is the wrong shape for FS-10 §2's staging rows in two ways that
/// both hide defects rather than showing them. It is seekable and it has a
/// <see cref="Stream.Length"/>, so a buffering loop that consulted either would pass in process and
/// throw against the real <c>Console.OpenStandardInput</c>; and it satisfies a whole read in one
/// call, so a loop that overwrote its running count instead of adding to it would never be asked to
/// add twice. <c>ForwardOnlyStream</c> in <c>Rendlio.Fuzz.Tests</c> is the same instrument for the
/// same reason, one seam over.
/// </para>
/// <para>
/// <paramref name="failAfter"/> is the third shape, and the only way to reach
/// <c>StdinStaging.Capture</c>'s inner failure guard: a pipe whose writer goes away mid-transfer.
/// FS-12 §10.3 owes no leftover on that path either.
/// </para>
/// </remarks>
/// <param name="payload">The bytes the pipe carries.</param>
/// <param name="chunk">The most bytes any one read may return.</param>
/// <param name="failAfter">
/// How many bytes to deliver before throwing <see cref="IOException"/>, or <see langword="null"/>
/// for a pipe that never breaks.
/// </param>
internal sealed class PipedInput(byte[] payload, int chunk = int.MaxValue, int? failAfter = null) : Stream
{
    private int _served;

    /// <summary>
    /// How many bytes this pipe has handed over — what tells a guard that stopped reading from one
    /// that read to the end and then discarded the surplus.
    /// </summary>
    internal int Served => _served;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        if (failAfter is int broken && _served >= broken)
        {
            throw new IOException("the pipe's writer went away");
        }

        int available = (failAfter ?? payload.Length) - _served;
        int wanted = Math.Min(Math.Min(count, chunk), Math.Min(available, payload.Length - _served));
        if (wanted <= 0)
        {
            return 0;
        }

        payload.AsSpan(_served, wanted).CopyTo(buffer.AsSpan(offset, wanted));
        _served += wanted;
        return wanted;
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        byte[] staging = new byte[buffer.Length];
        int read = Read(staging, 0, staging.Length);
        staging.AsSpan(0, read).CopyTo(buffer);
        return read;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
