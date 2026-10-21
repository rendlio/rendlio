using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Rendlio.Playground.Api.Conversions;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// What <see cref="UploadForm.DrainAsync"/> claims for itself: how far it reads, whose ceiling it
/// leaves alone, and that nothing it meets on the way is worth failing a request over.
/// </summary>
/// <remarks>
/// <para><b>Driven directly rather than over HTTP</b>, and that is the point of the class. The ladder
/// suite's slow-caller rows prove the drain HAPPENS and that the caller gets FS-16 §3.1's envelope
/// because of it; none of them can see how far it read, whether it moved the connection's own limit,
/// or what it did with a body that failed mid-read. Every one of those is a claim in the method's
/// remarks and each fails silently when it is wrong — the first version of this change got the second
/// one backwards and only the Linux leg of <c>apps-ci</c> noticed, on a row about something else.</para>
/// <para>A <see cref="DefaultHttpContext"/> carries no <c>IHttpMaxRequestBodySizeFeature</c> unless a
/// test gives it one, which is what makes the rest possible: the drain's own arithmetic is then the
/// only bound in force, and it is the arithmetic under test.</para>
/// </remarks>
public sealed class UploadDrainTests
{
    /// <summary>What a body that declared no length is allowed, spelled as the method spells it.</summary>
    private const long Allowance = UploadForm.MaxRequestBytes + UploadForm.DrainAllowanceBytes;

    [Fact]
    public async Task A_body_that_ends_inside_the_allowance_is_read_to_its_end()
    {
        // The ordinary case, and the one the refusal depends on: a caller a little over the cap has
        // a body the server can finish. "Finish" is the whole requirement — a drain that stopped
        // early would leave the tail for the framework's five-second window, which is the defect.
        var body = new MemoryStream(new byte[256 * 1024]);
        var context = new DefaultHttpContext();
        context.Request.Body = body;

        await UploadForm.DrainAsync(context.Request, default);

        body.Position.ShouldBe(body.Length, "the body was not read to its end");
    }

    [Fact]
    public async Task A_body_that_declared_no_length_stops_at_the_cap_and_the_allowance()
    {
        // The chunked half. There is no declaration to bound the drain by, so what bounds it is the
        // most such a caller was ever allowed to send — and this is the backstop the whole method
        // needs to have: a stream that neither ends nor fails must not be an endless loop.
        var body = new EndlessStream();
        var context = new DefaultHttpContext();
        context.Request.Body = body;

        context.Request.ContentLength.ShouldBeNull("a chunked request declares no length");

        await UploadForm.DrainAsync(context.Request, default);

        body.BytesRead.ShouldBe(Allowance, "an undeclared body gets the cap and the allowance");
    }

    [Fact]
    public async Task A_body_that_fails_mid_read_is_not_a_fault_the_drain_reports()
    {
        // The refusal is already written and flushed when this runs, so there is no answer left for
        // an exception to change — only a request that was answered correctly and then logged as an
        // error. Both shapes: Kestrel's own 413 for MaxRequestBodySize is a BadHttpRequestException
        // and therefore an IOException, and a caller whose connection dropped is a plain one.
        var context = new DefaultHttpContext();
        context.Request.Body = new FailingStream(new IOException("the connection went away"));

        await UploadForm.DrainAsync(context.Request, default);

        context.Request.Body = new FailingStream(
            new BadHttpRequestException("too large", StatusCodes.Status413PayloadTooLarge));

        await UploadForm.DrainAsync(context.Request, default);
    }

    [Fact]
    public async Task A_caller_who_has_hung_up_is_not_a_fault_the_drain_reports()
    {
        // The abort arrives on this read as a cancellation, and it is the commonest of the three:
        // a caller who read the 413 and closed, or a host shutting down. Same answer — there is
        // nobody left to tell.
        using var hungUp = new CancellationTokenSource();
        await hungUp.CancelAsync();

        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(new byte[4096]);

        await UploadForm.DrainAsync(context.Request, hungUp.Token);
    }

    [Fact]
    public async Task A_caller_who_hangs_up_mid_drain_stops_the_drain_where_they_hung_up()
    {
        // The row above proves the drain does not FAULT on a caller who has gone; this one proves it
        // is handed the token at all — and no other row can. Drop the token from the read and every
        // assertion in this class still holds: nothing faults, the arithmetic rows pass their bounds,
        // and a drain that has lost its caller reads on to the full 10 MB allowance with the response
        // long since committed and nobody at the other end. The stream honours whatever token it is
        // given, the way a real body does, so what this measures is whether it is given one.
        using var hungUp = new CancellationTokenSource();

        var body = new EndlessStream(hungUp);
        var context = new DefaultHttpContext();
        context.Request.Body = body;

        await UploadForm.DrainAsync(context.Request, hungUp.Token);

        body.BytesRead.ShouldBeGreaterThan(0, "the drain never read anything at all");
        body.BytesRead.ShouldBeLessThan(Allowance, "the drain read on past a caller who had gone");
    }

    [Fact]
    public async Task A_declared_body_larger_than_the_cap_is_drained_to_what_it_declared()
    {
        // The 11 MB row (FS-16 §13 play-oversized-11mb) as arithmetic. A drain bounded by the cap
        // plus the allowance stops 900 KB short of an 11 MB body, and a caller who is still writing
        // when the server stops reading gets the connection cut with the 413 undelivered — which is
        // what the FIRST version of this change did, and what the Linux leg of apps-ci caught while
        // Windows passed it. What a body declares is therefore what bounds the drain.
        long declared = 11 * 1024 * 1024;

        var body = new EndlessStream();
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = declared;

        await UploadForm.DrainAsync(context.Request, default);

        body.BytesRead.ShouldBeGreaterThan(
            declared,
            "an 11 MB caller has to be read to the end of their 11 MB, not to the cap");
        body.BytesRead.ShouldBe(declared + UploadForm.DrainAllowanceBytes);
    }

    [Fact]
    public async Task The_connections_own_ceiling_is_left_exactly_as_it_was()
    {
        // The drain reads; it does not re-decide how much this connection may carry. On the header
        // half nothing has touched the body yet, so the feature is still writable and lowering it
        // here WOULD take effect — that is the trap, not a safety. Kestrel's own limit, or whatever
        // the stream half fixed it to on the way in, is the policy.
        var socket = new BodySizeFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(socket);
        context.Request.Body = new MemoryStream(new byte[1024]);

        await UploadForm.DrainAsync(context.Request, default);

        socket.MaxRequestBodySize.ShouldBeNull("the drain must not touch the connection's ceiling");
    }

    /// <summary>The connection-level ceiling, as a feature a test can read back.</summary>
    private sealed class BodySizeFeature : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly { get; set; }

        public long? MaxRequestBodySize { get; set; }
    }

    /// <summary>A body that never ends, so that the drain's own ceiling is the only one in force.</summary>
    /// <remarks>
    /// It honours the token it is handed, the way a real body does. That is what lets one row here
    /// ask whether the drain hands it one at all — a claim no other row can see, because a drain that
    /// dropped the token would still never fault.
    /// </remarks>
    private sealed class EndlessStream : Stream
    {
        private readonly CancellationTokenSource? _hangUp;

        /// <param name="hangUp">
        /// Cancelled once the first read has been served, standing in for a caller who goes away
        /// mid-drain. Null for a caller who simply never stops sending.
        /// </param>
        internal EndlessStream(CancellationTokenSource? hangUp = null)
        {
            _hangUp = hangUp;
        }

        internal long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => BytesRead;
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return ValueTask.FromCanceled<int>(cancellationToken);
            }

            BytesRead += buffer.Length;
            _hangUp?.Cancel();

            return ValueTask.FromResult(buffer.Length);
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush()
        {
            // Nothing is buffered; a read-only stream has nothing to flush.
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    /// <summary>A body whose first read fails, with whichever exception the test is about.</summary>
    private sealed class FailingStream : Stream
    {
        private readonly Exception _failure;

        internal FailingStream(Exception failure)
        {
            _failure = failure;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => 0;
            set => throw new NotSupportedException();
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(_failure);

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush()
        {
            // Nothing is buffered; a read-only stream has nothing to flush.
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }
}
