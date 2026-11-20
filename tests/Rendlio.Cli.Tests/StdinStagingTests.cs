using System.Security.Cryptography;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>StdinStaging</c> — the buffering half of FS-10 §2's <c>-</c>, at the level its loop lives at.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="CliStdinStdoutFixtureTests"/> holds <c>spec/fixtures/PARSE/cli-stdin-stdout</c>'s rows
/// and reaches this type through <c>convert</c>, which is the right level for what a user meets. It
/// is the wrong level for the copy loop, and in two directions. Its in-process rows hand the staging
/// a <see cref="MemoryStream"/> over the fixture's 75 bytes and its spawned rows put the same 75
/// through a real pipe, so in both the loop takes <b>one</b> read that carries anything — one hash
/// block, one comparison against the ceiling — and the arithmetic that spans iterations is never
/// asked to be right. And a payload the size a real ceiling admits (FS-12 §5 defaults to 500 MB)
/// cannot go through <c>convert</c> in a unit test at all.
/// </para>
/// <para>
/// So the rows here are the ones that need many iterations or an unfriendly stream:
/// <see cref="PipedInput"/> is forward-only, has no <see cref="Stream.Length"/>, delivers as few
/// bytes per read as it is told to, and can break in the middle. What they protect is not a
/// nicety — the count is checked <em>as the bytes buffer</em> precisely so that a hostile pipe
/// cannot fill the disk (FS-12 §5, FS-10 §2), and a count that lost track across reads would
/// either stop early on an honest input or never stop at all on a hostile one.
/// </para>
/// </remarks>
public sealed class StdinStagingTests
{
    /// <summary>
    /// A ceiling no row here means to cross. Well over every payload below, so a row about the copy
    /// loop is never accidentally a row about the guard.
    /// </summary>
    private const long Generous = 16L * 1024 * 1024;

    /// <summary>
    /// A payload comfortably past <c>StdinStaging</c>'s 80 KiB copy buffer, and not a multiple of
    /// it: full-buffer reads, then a partial one.
    /// </summary>
    private const int PastTheCopyBuffer = (1024 * 1024) + 7;

    [Fact]
    public void A_pipe_delivering_one_byte_at_a_time_is_staged_whole()
    {
        // The loop across iterations, with the smallest chunk a stream may legally return. A count
        // that took the last read's size rather than accumulating would stage one byte here and
        // report a one-byte input the sniff would refuse — for a workbook that arrived intact.
        byte[] payload = Payload(300);
        using var scratch = new Scratch();
        using var input = new PipedInput(payload, chunk: 1);

        using var staged = StdinStaging.Capture(input, scratch.StagingPath, Generous);

        staged.Identity.SizeBytes.ShouldBe(payload.Length);
        staged.Identity.Sha256.ShouldBe(
            Digest(payload),
            "FS-09 §2's input.sha256 covers the bytes that arrived, and they arrived in 300 pieces.");

        Drain(staged.Bytes).ShouldBe(payload);
    }

    [Fact]
    public void A_payload_past_the_copy_buffer_is_staged_whole()
    {
        // The same loop from the other side: reads that fill the buffer, and a short last one. The
        // hash is incremental (IncrementalHash.AppendData per chunk), so this is also the row that
        // says the digest of thirteen blocks equals the digest of the whole.
        byte[] payload = Payload(PastTheCopyBuffer);
        using var scratch = new Scratch();
        using var input = new PipedInput(payload);

        using var staged = StdinStaging.Capture(input, scratch.StagingPath, Generous);

        staged.Identity.SizeBytes.ShouldBe(payload.Length);
        staged.Identity.Sha256.ShouldBe(Digest(payload));
        Drain(staged.Bytes).ShouldBe(payload);
    }

    [Fact]
    public void A_drip_fed_pipe_still_stops_one_byte_past_the_ceiling()
    {
        // The guard, under the read pattern that makes it hardest: the stop has to be recomputed
        // against a running count on every pass. `Served` is what makes the promise observable —
        // FS-12 §5's defence is worthless if the pipe is drained first and the surplus discarded
        // afterwards, and only the writer's side can tell those two apart.
        const long Ceiling = 100;
        byte[] payload = Payload(300);
        using var scratch = new Scratch();
        using var input = new PipedInput(payload, chunk: 1);

        using var staged = StdinStaging.Capture(input, scratch.StagingPath, Ceiling);

        staged.Identity.SizeBytes.ShouldBe(Ceiling + 1);
        input.Served.ShouldBe(
            (int)Ceiling + 1,
            "exactly one byte past the ceiling is read: the least that makes the breach visible to "
            + "FS-12 §3.1 step 1, and the most a hostile pipe gets to cost.");

        Drain(staged.Bytes).ShouldBe(payload[..((int)Ceiling + 1)]);
    }

    [Fact]
    public void A_payload_exactly_at_the_ceiling_is_staged_whole()
    {
        // FS-12 §5 is a ceiling and not a target: the largest legal input is the one at it. The
        // staging asks for one byte more, does not get it, and stops — so the length the walk
        // compares is the payload's own and the run proceeds.
        byte[] payload = Payload(300);
        using var scratch = new Scratch();
        using var input = new PipedInput(payload, chunk: 64);

        using var staged = StdinStaging.Capture(input, scratch.StagingPath, payload.Length);

        staged.Identity.SizeBytes.ShouldBe(payload.Length);
        staged.Bytes.Length.ShouldBe(
            payload.Length,
            "this is the value GuardedPackage.Open compares against RENDLIO_MAX_FILE_SIZE, and "
            + "FS-12 §3.1 step 1 refuses on greater-than.");

        staged.Identity.Sha256.ShouldBe(Digest(payload));
    }

    [Fact]
    public void The_largest_ceiling_FS12_admits_does_not_wrap_the_stop()
    {
        // FS-12 §5 admits any positive value in the row's type, so long.MaxValue is a configuration
        // a user may set and not a pathological one. Add one to it and the stop goes negative: the
        // loop then never runs, zero bytes stage, and every piped conversion on that box is refused
        // as "not a ZIP archive" for a workbook that was never read. Saturating is why it does not.
        byte[] payload = Payload(300);
        using var scratch = new Scratch();
        using var input = new PipedInput(payload, chunk: 97);

        using var staged = StdinStaging.Capture(input, scratch.StagingPath, long.MaxValue);

        staged.Identity.SizeBytes.ShouldBe(payload.Length);
        staged.Identity.Sha256.ShouldBe(Digest(payload));
    }

    [Fact]
    public void The_staged_stream_is_seekable_rewound_and_as_long_as_the_identity_says()
    {
        // Why this is a file and not a buffer (FS-12 §3.1 step 6): every part of a container is
        // reached through a central-directory offset, so the stream the walk gets must seek. It
        // must also be at nought — GuardedPackage reads a signature first, and a stream left at
        // its end would look like an empty input to a run that had just staged a whole workbook.
        byte[] payload = Payload(1_024);
        using var scratch = new Scratch();
        using var input = new PipedInput(payload, chunk: 300);

        using var staged = StdinStaging.Capture(input, scratch.StagingPath, Generous);

        staged.Bytes.CanSeek.ShouldBeTrue();
        staged.Bytes.CanRead.ShouldBeTrue();
        staged.Bytes.Position.ShouldBe(0);
        staged.Bytes.Length.ShouldBe(staged.Identity.SizeBytes);
    }

    [Fact]
    public void A_rewound_view_is_disposable_without_taking_the_staging_file_with_it()
    {
        // The reason BorrowedStream exists, and the one claim about it no end-to-end row can make.
        // FS-07 §8.2 hashes the input's own bytes a second time for a --deterministic run's
        // document id, and WorkbookConversion.For's second argument is documented as a stream the
        // PIPELINE disposes — while this file's handle is the only one there is, and closing it is
        // what deletes the file (FileOptions.DeleteOnClose). So the pipeline is handed a view.
        //
        // A view that forwarded its Dispose would delete the staged input in the middle of a run,
        // and every row that reaches this through `convert` would still pass: the hash has already
        // been taken by then, ConvertCommand's finally disposes idempotently, and the document is
        // produced from memory. It would show up as a vanished temp file under a debugger and
        // nowhere else, which is why it is asserted here.
        byte[] payload = Payload(512);
        using var scratch = new Scratch();
        using var input = new PipedInput(payload, chunk: 64);

        using var staged = StdinStaging.Capture(input, scratch.StagingPath, Generous);

        // Read to the end first: the container walk leaves the handle wherever it finished, and
        // Rewound is what puts FS-07 §8.2's second pass back at the first byte.
        Drain(staged.Bytes).ShouldBe(payload);
        staged.Bytes.Position.ShouldBe(payload.Length);

        using (Stream view = staged.Rewound())
        {
            view.CanRead.ShouldBeTrue();
            view.CanSeek.ShouldBeTrue();
            view.Length.ShouldBe(payload.Length);
            Drain(view).ShouldBe(payload, "FS-07 §8.2 hashes the input from its first byte.");

            // Read-only, and not merely by convention: writing through a view whose owner is
            // mid-run would move the position of a stream the walk is still using.
            view.CanWrite.ShouldBeFalse();
            Should.Throw<NotSupportedException>(() => view.Write([0], 0, 1));
            Should.Throw<NotSupportedException>(() => view.SetLength(0));
            Should.NotThrow(view.Flush);
        }

        File.Exists(scratch.StagingPath).ShouldBeTrue(
            "the view was disposed and the staging file must not have been: it is the run's input "
            + "and FS-12 §10.3 owns its deletion, in ConvertCommand's top-level finally.");

        // And it is still usable, which is the same claim from the other side.
        using Stream second = staged.Rewound();
        second.Length.ShouldBe(payload.Length);
    }

    [Fact]
    public void A_leftover_at_the_staging_path_is_truncated_rather_than_appended_to()
    {
        // The staging name is fixed (FS-10 OPEN-17), so residue from a crashed prior run is a case
        // that will happen. FileMode.Create is what makes the fixed name safe to reuse, and the
        // ceiling here says why it matters rather than merely being tidy: the length the walk
        // compares is this file's, so 5 000 stale bytes under a 100-byte ceiling would refuse a run
        // for bytes it never received.
        byte[] leftover = [.. Enumerable.Repeat((byte)0xEE, 5_000)];
        byte[] payload = Payload(10);
        using var scratch = new Scratch();
        File.WriteAllBytes(scratch.StagingPath, leftover);

        using var input = new PipedInput(payload);
        using var staged = StdinStaging.Capture(input, scratch.StagingPath, ceiling: 100);

        staged.Identity.SizeBytes.ShouldBe(payload.Length);
        staged.Bytes.Length.ShouldBe(payload.Length);
        Drain(staged.Bytes).ShouldBe(payload);
    }

    [Fact]
    public void A_pipe_that_fails_mid_read_leaves_no_staging_file()
    {
        // The file is created before the first read, so a pipe that breaks halfway is the one path
        // where nothing outside Capture holds a handle to clean up: ConvertCommand's top-level
        // finally sees a null staging, because the constructor never returned. FS-12 §10.3 owes no
        // leftover here either, which is what Capture's own catch is for.
        using var scratch = new Scratch();
        using var input = new PipedInput(Payload(4_096), chunk: 512, failAfter: 1_024);

        Should.Throw<IOException>(() => CaptureAndRelease(input, scratch.StagingPath, Generous));

        input.Served.ShouldBe(1_024, "the row is only about a mid-transfer failure if bytes moved.");
        scratch.ShouldBeEmpty();
    }

    [Fact]
    public void Capture_states_its_argument_contract_before_it_creates_anything()
    {
        // The order is the point as much as the exceptions are: a rejected argument must not leave
        // a staging file behind, and a ceiling of zero is the one that would if the checks moved
        // below the FileStream.
        using var scratch = new Scratch();
        using var input = new PipedInput(Payload(8));

        Should.Throw<ArgumentNullException>(
            () => CaptureAndRelease(null!, scratch.StagingPath, Generous));

        Should.Throw<ArgumentNullException>(() => CaptureAndRelease(input, null!, Generous));

        Should.Throw<ArgumentOutOfRangeException>(
            () => CaptureAndRelease(input, scratch.StagingPath, 0));

        Should.Throw<ArgumentOutOfRangeException>(
            () => CaptureAndRelease(input, scratch.StagingPath, -1));

        scratch.ShouldBeEmpty();
    }

    [Fact]
    public void The_staging_file_exists_for_the_life_of_the_capture_and_not_after()
    {
        // FileOptions.DeleteOnClose is the single deletion mechanism, so the handle's lifetime *is*
        // the file's. Both halves are load-bearing: the walk seeks over the file for the whole run,
        // and FS-12 §10.3 leaves nothing behind after it.
        byte[] payload = Payload(64);
        using var scratch = new Scratch();
        using var input = new PipedInput(payload);

        using var staged = StdinStaging.Capture(input, scratch.StagingPath, Generous);

        staged.Path.ShouldBe(scratch.StagingPath);
        File.Exists(scratch.StagingPath).ShouldBeTrue(
            "the container walk reads this file through the whole of the Parse stage.");

        staged.Dispose();
        scratch.ShouldBeEmpty();

        // The `using` above now disposes a second time, which is the shape ConvertCommand's
        // top-level finally makes when the body has already released the staging: idempotent,
        // because FS-12 §10.3's cleanup runs on every path out and may therefore run twice.
    }

    /// <summary>
    /// A payload whose bytes are a function of their index, so a truncation or a re-ordering shows
    /// up in the digest and not only in the length.
    /// </summary>
    /// <param name="length">How many bytes.</param>
    /// <returns>The payload.</returns>
    private static byte[] Payload(int length) =>
        [.. Enumerable.Range(0, length).Select(static index => (byte)(index % 251))];

    /// <summary>The FS-09 §2 spelling of a SHA-256: lower-case hex.</summary>
    /// <param name="bytes">What to hash.</param>
    /// <returns>The digest.</returns>
    private static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Everything left on the staged stream, from wherever it is.</summary>
    /// <param name="stream">The staged bytes.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Drain(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>
    /// Captures and releases in one statement — for the rows whose subject is the throw rather than
    /// the capture, where a bare call would leave an undisposed handle for CA2000 to object to.
    /// </summary>
    /// <param name="standardInput">The pipe.</param>
    /// <param name="path">The staging path.</param>
    /// <param name="ceiling">The FS-12 §5 file-size ceiling.</param>
    private static void CaptureAndRelease(Stream standardInput, string path, long ceiling)
    {
        using var staged = StdinStaging.Capture(standardInput, path, ceiling);
        staged.Identity.ShouldNotBeNull();
    }

    /// <summary>
    /// A staging directory of one row's own, and the assertion that the row left it as it found it.
    /// </summary>
    /// <remarks>
    /// A directory rather than a path, for <c>CliStdinStdoutFixtureTests.Staging</c>'s reason: "the
    /// staging file is gone" is a statement about an empty directory rather than about the one name
    /// somebody remembered to check.
    /// </remarks>
    private sealed class Scratch : IDisposable
    {
        /// <summary>The scratch directory.</summary>
        internal string Folder { get; } =
            Directory.CreateTempSubdirectory("rendlio-stdin-staging-").FullName;

        /// <summary>The staging path inside it.</summary>
        internal string StagingPath => Path.Combine(Folder, "staged" + StdinStaging.NameSuffix);

        /// <summary>Asserts nothing was left behind.</summary>
        internal void ShouldBeEmpty() =>
            Directory.EnumerateFileSystemEntries(Folder)
                .Select(Path.GetFileName)
                .ShouldBeEmpty(
                    "FS-12 §10.3's promise is 'no leftover', and it has to hold on the paths that "
                    + "never returned a staging for anything else to clean up.");

        /// <inheritdoc/>
        public void Dispose() => Directory.Delete(Folder, recursive: true);
    }
}
