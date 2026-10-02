using Rendlio.Ooxml;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// The invariant the whole FS-12 §14 programme rests on: <see cref="FuzzTarget"/> absorbs exactly
/// the refusals a target declares and lets everything else escape.
/// </summary>
/// <remarks>
/// <para>Nothing else in this suite can pin that. The seeds and their mutations prove the
/// refusals are absorbed — "no undeclared exception came back" is what they assert — but they
/// cannot prove the other direction, because an input that produces an undeclared exception is by
/// definition a bug we do not have yet. A target whose catch clause had been widened to
/// <c>catch (Exception)</c> would pass every other test here, then fuzz for two hours a night for
/// the rest of the project and report success no matter what it found.</para>
/// <para>The targets are therefore driven with a synthetic <c>exercise</c> that throws on demand:
/// the mechanism is under test, not the engine. What each real target actually declares is pinned
/// by the hostile seeds in <see cref="FuzzTargetReplayTests"/>.</para>
/// </remarks>
public class FuzzTargetContractTests
{
    private const string PartName = "xl/worksheets/sheet1.xml";

    private static ResourceLimits Limits => ResourceLimits.Defaults;

    [Fact]
    public void Run_absorbs_a_refusal_the_target_declares()
    {
        FuzzTarget target = Throwing(DepthRefusal(), IsGuardRefusal);

        // Nothing to assert beyond "returns": under AFL, returning IS the verdict — the input was
        // handled, the guard did its job, and the iteration is not a finding.
        Should.NotThrow(() => target.Run(Input(), Limits));
    }

    [Fact]
    public void Run_lets_an_exception_the_target_does_not_declare_escape()
    {
        // The finding path. AFL reads the unhandled exception as FAULT_CRASH; if this ever stops
        // throwing, every nightly run goes green and stays green.
        FuzzTarget target = Throwing(new InvalidOperationException("simulated engine defect"), IsGuardRefusal);

        InvalidOperationException escaped = Should.Throw<InvalidOperationException>(
            () => target.Run(Input(), Limits));

        escaped.Message.ShouldBe("simulated engine defect");
    }

    [Fact]
    public void Run_consults_the_targets_own_predicate_rather_than_a_fixed_type_list()
    {
        // FuzzTarget's remarks make the declared set a per-target review decision. Proving the
        // predicate is what decides — not a hardcoded catch that happens to agree with every
        // current target — is what keeps that true as targets are added.
        FuzzTarget permissive = Throwing(
            new InvalidOperationException("declared by this target only"),
            static ex => ex is InvalidOperationException);

        Should.NotThrow(() => permissive.Run(Input(), Limits));

        FuzzTarget strict = Throwing(DepthRefusal(), static _ => false);

        Should.Throw<ResourceLimitException>(() => strict.Run(Input(), Limits));
    }

    [Fact]
    public void Replay_names_the_declared_refusal_and_the_code_that_produced_it()
    {
        ResourceLimitException refusal = DepthRefusal();
        FuzzTarget target = Throwing(refusal, IsGuardRefusal);

        string outcome = target.Replay(Input(), Limits);

        // The nightly triage step pipes this line into the artifact a human reads first, so it has
        // to carry the exception type and the W-code, not just "failed".
        outcome.ShouldStartWith("Synthetic: refused as declared — ");
        outcome.ShouldContain(nameof(ResourceLimitException));
        outcome.ShouldContain(refusal.Message);
    }

    [Fact]
    public void Replay_lets_an_undeclared_exception_escape_so_the_runtime_prints_the_stack()
    {
        // Deliberately not caught and formatted: the managed stack trace the runtime writes on an
        // unhandled exception is the whole value of the reproduction command (FS-12 §14.5).
        FuzzTarget target = Throwing(new InvalidOperationException("simulated engine defect"), IsGuardRefusal);

        Should.Throw<InvalidOperationException>(() => target.Replay(Input(), Limits));
    }

    [Fact]
    public void Replay_reports_the_input_length_even_when_the_exercise_closes_the_stream()
    {
        // GuardedXml owns and closes the stream it is handed (XmlReaderSettings.CloseInput), so
        // Length is gone by the time Replay formats its line. Reading it up front is load-bearing:
        // an ObjectDisposedException here would surface in triage as a crash of its own.
        byte[] payload = [1, 2, 3, 4, 5, 6, 7];
        FuzzTarget target = new(
            "Synthetic",
            "fuzz-synthetic",
            "Closes the stream it is given, as the guarded XML reader does.",
            static (stream, _) => stream.Dispose(),
            IsGuardRefusal);

        string outcome = target.Replay(new MemoryStream(payload, writable: false), Limits);

        outcome.ShouldBe("Synthetic: completed — 7 input byte(s), no refusal.");
    }

    [Fact]
    public void Both_entry_points_hand_the_exercise_a_seekable_rewound_copy_of_a_forward_only_input()
    {
        // The only reason FuzzTarget.Buffer exists. AFL delivers its input on stdin, which seeks
        // nowhere, while the ZIP walk reads by central-directory offset and the XML guard rewinds
        // to the prolog to tell W8009 from W1004. Without the copy both of those are dead code
        // under the fuzzer — silently, and only under the fuzzer.
        byte[] payload = [0x50, 0x4B, 0x03, 0x04, 0xFF, 0x00, 0x41];

        Observed run = Observe(payload, (target, stream) => target.Run(stream, Limits));
        Observed replay = Observe(payload, (target, stream) => target.Replay(stream, Limits));

        foreach (Observed observed in new[] { run, replay })
        {
            observed.CanSeek.ShouldBeTrue();
            observed.Position.ShouldBe(0L);
            observed.Length.ShouldBe(payload.Length);
            observed.Bytes.ShouldBe(payload);
        }
    }

    [Fact]
    public void The_callers_stream_is_not_disposed_by_either_entry_point()
    {
        // "The caller keeps ownership" — FuzzTarget's own contract. Under AFL the caller is
        // SharpFuzz, and in persistent mode it reuses the stdin stream across iterations.
        using var input = new MemoryStream([1, 2, 3], writable: false);
        FuzzTarget target = Throwing(DepthRefusal(), IsGuardRefusal);

        target.Run(input, Limits);
        input.Position = 0;
        target.Replay(input, Limits);

        Should.NotThrow(() => input.Position = 0);
    }

    [Fact]
    public void Replaying_the_same_input_twice_produces_the_same_line()
    {
        // Determinism is a product feature (FS-00 §3 R4), and for this harness it is also what
        // makes a triaged crash re-triageable: a repro that describes itself differently on the
        // second run is not a repro. Every committed seed, refusals included.
        foreach (FuzzTarget target in FuzzTargets.All)
        {
            foreach (string seed in RepoTree.Seeds(target.Name))
            {
                using FileStream first = File.OpenRead(seed);
                string once = target.Replay(first, Limits);

                using FileStream second = File.OpenRead(seed);
                string again = target.Replay(second, Limits);

                again.ShouldBe(once, seed);
            }
        }
    }

    [Fact]
    public void Program_Run_rejects_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(() => Program.Run(null!, TextWriter.Null, TextWriter.Null))
            .ParamName.ShouldBe("args");
        Should.Throw<ArgumentNullException>(() => Program.Run([], null!, TextWriter.Null))
            .ParamName.ShouldBe("stdout");
        Should.Throw<ArgumentNullException>(() => Program.Run([], TextWriter.Null, null!))
            .ParamName.ShouldBe("stderr");
    }

    private static bool IsGuardRefusal(Exception ex) => ex is ContainerGuardException;

    private static ResourceLimitException DepthRefusal() =>
        new(LimitKind.XmlDepth, ResourceLimits.Defaults.MaxXmlDepth, PartName);

    private static MemoryStream Input() => new([0x3C, 0x3F, 0x78, 0x6D, 0x6C], writable: false);

    /// <summary>A target whose engine call always throws <paramref name="failure"/>.</summary>
    /// <param name="failure">What the exercise throws.</param>
    /// <param name="isDeclaredRefusal">The target's declared-refusal predicate.</param>
    /// <returns>The synthetic target.</returns>
    private static FuzzTarget Throwing(Exception failure, Func<Exception, bool> isDeclaredRefusal) =>
        new(
            "Synthetic",
            "fuzz-synthetic",
            "Throws on demand; exists to test the harness, not the engine.",
            (_, _) => throw failure,
            isDeclaredRefusal);

    /// <summary>What the exercise saw of the stream it was handed.</summary>
    /// <param name="CanSeek">Whether it could seek.</param>
    /// <param name="Position">Where it started.</param>
    /// <param name="Length">The length it could ask for.</param>
    /// <param name="Bytes">What it read.</param>
    private sealed record Observed(bool CanSeek, long Position, long Length, byte[] Bytes);

    /// <summary>Drives one entry point over a forward-only stream and reports what it delivered.</summary>
    /// <param name="payload">The input bytes.</param>
    /// <param name="entryPoint">Either <c>Run</c> or <c>Replay</c>.</param>
    /// <returns>What the exercise observed.</returns>
    private static Observed Observe(byte[] payload, Action<FuzzTarget, Stream> entryPoint)
    {
        Observed? observed = null;
        FuzzTarget target = new(
            "Synthetic",
            "fuzz-synthetic",
            "Records the stream it is handed.",
            (stream, _) =>
            {
                bool canSeek = stream.CanSeek;
                long position = stream.Position;
                long length = stream.Length;

                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                observed = new Observed(canSeek, position, length, copy.ToArray());
            },
            IsGuardRefusal);

        using var forwardOnly = new ForwardOnlyStream(payload);
        entryPoint(target, forwardOnly);

        Assert.NotNull(observed);
        return observed;
    }

    /// <summary>
    /// stdin, as AFL delivers it: readable, unseekable, and with no length to ask for. Both
    /// <see cref="Stream.Length"/> and <see cref="Stream.Position"/> throw here, so a target that
    /// consulted the caller's stream instead of the buffered copy fails loudly rather than
    /// quietly reading nothing.
    /// </summary>
    /// <param name="payload">The bytes to serve.</param>
    private sealed class ForwardOnlyStream(byte[] payload) : Stream
    {
        private readonly MemoryStream _inner = new(payload, writable: false);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => _inner.Read(buffer);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
