using Rendlio.Ooxml;

namespace Rendlio.Cli.Tests;

/// <summary>
/// One invocation of the binary, in process: the exit code it returned and everything it wrote to
/// its diagnostics writer.
/// </summary>
/// <remarks>
/// <para>
/// In process and not as a spawned executable, deliberately. FS-10 §1 splits the two streams by
/// purpose — every human line to stderr, stdout reserved for document bytes under <c>-o -</c> — and
/// what a test can observe of that split from outside is limited by which invocations it thought to
/// try. Driving <see cref="RendlioCli.Run(IReadOnlyList{string}, TextWriter)"/> with a writer of its own asserts the routing directly,
/// and <c>StreamDisciplineTests</c> asserts the other half at the source level, where "nothing under
/// <c>src/</c> touches standard output" is a statement about every assembly a run loads rather than
/// about a sample of them.
/// </para>
/// <para>
/// It also keeps these tests runnable under the no-build step CI drives this project with
/// (<c>build.yml</c>'s "CLI spec snapshot check"): a referenced executable's assembly is copied into
/// this project's output but its host configuration is not, so a spawn would be testing whatever
/// happened to be on disk.
/// </para>
/// </remarks>
/// <param name="ExitCode">The process exit code the run would have returned.</param>
/// <param name="Diagnostics">Everything written to the diagnostics writer, newlines normalised to LF.</param>
internal sealed record CliRun(int ExitCode, string Diagnostics)
{
    /// <summary>
    /// The date the runs below use for FS-10 §2's <c>--reference-date</c> default, "today UTC".
    /// </summary>
    /// <remarks>
    /// Fixed, so a report's <c>options.referenceDate</c> is an assertable value rather than
    /// whatever day the suite happened to run on — which is the whole reason
    /// <c>RendlioCli.Run</c> takes the date as an argument.
    /// </remarks>
    internal static DateOnly Today { get; } = new(2026, 8, 19);

    /// <summary>
    /// The sixteen bytes FS-07 §8.6 makes a non-deterministic document's <c>/ID</c>, for these runs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A constant, and it has to be one. The real host takes them from the platform's cryptographic
    /// source (<see cref="CliHost.Process"/>), which is exactly what a suite cannot have: a document
    /// whose id changed per run is a document no assertion can compare. What these rows are entitled
    /// to assert is that the engine writes the bytes it was handed — FS-07 §8.6 makes the randomness
    /// the host's — and a test that generated its own would be asserting that the platform's random
    /// source works.
    /// </para>
    /// <para>
    /// Supplied rather than defaulted on <see cref="CliHost"/>, because "no entropy" is a real state
    /// there and its answer is a refusal: a run that is not <c>--deterministic</c> and finds none is
    /// exit 5 rather than given zeroes, which would put a fixed id into a document claiming a random
    /// one. The same value <c>Rendlio.Engine.Tests</c>' own <c>ConversionRun</c> uses, for the same
    /// reason.
    /// </para>
    /// <para>
    /// <b>Declared above <see cref="Host"/>, and it has to be.</b> A static property initialiser
    /// runs in declaration order, so a <see cref="Host"/> written first would read this one before
    /// it was assigned and take <see cref="ReadOnlyMemory{T}"/>'s empty default — which the engine
    /// then refuses as "carries 0", the one failure this whole value exists to avoid.
    /// </para>
    /// </remarks>
    private static ReadOnlyMemory<byte> Entropy { get; } = new byte[]
    {
        0xA0, 0xA1, 0xA2, 0xA3, 0xB0, 0xB1, 0xB2, 0xB3,
        0xC0, 0xC1, 0xC2, 0xC3, 0xD0, 0xD1, 0xD2, 0xD3,
    };

    /// <summary>
    /// The host context these runs use: outside the sandbox, on <see cref="Today"/>, with an
    /// environment that holds nothing.
    /// </summary>
    /// <remarks>
    /// An empty environment rather than the process's, so an FS-12 §5 override set on the machine
    /// running the suite — or by a sibling test — cannot change what these assertions measure.
    /// </remarks>
    /// <remarks>
    /// <para>
    /// <c>StandardInput</c> and <c>StdinStagingPath</c> are left at <see cref="CliHost"/>'s own
    /// defaults: nothing piped in, staged where a real process would stage it. <b>A suite that
    /// pipes must supply its own staging path</b> — the default is per-process (FS-10 OPEN-17) and
    /// one test host runs every class in this assembly, so two classes piping through this host at
    /// once would meet on a <see cref="FileShare.None"/> handle.
    /// <c>CliStdinStdoutFixtureTests</c> is the worked example.
    /// </para>
    /// </remarks>
    internal static CliHost Host { get; } = new(SandboxPolicy.Off, Today, static _ => null)
    {
        Entropy = Entropy,
    };

    /// <summary>Runs the binary with the given arguments, outside the sandbox.</summary>
    /// <param name="args">The arguments, without the executable name.</param>
    /// <returns>The run.</returns>
    internal static CliRun Of(params string[] args) => With(Host, args);

    /// <summary>Runs the binary under a stated sandbox policy.</summary>
    /// <param name="sandbox">The FS-12 §16 policy for the run.</param>
    /// <param name="args">The arguments, without the executable name.</param>
    /// <returns>The run.</returns>
    /// <remarks>
    /// A value rather than <c>RENDLIO_SANDBOX</c> in the process environment: the real policy is
    /// read once per process (FS-12 §16), so a test that set the variable would decide the mode for
    /// every other test in the assembly and for whichever of them happened to run first.
    /// </remarks>
    internal static CliRun With(SandboxPolicy sandbox, params string[] args) =>
        With(Host with { Sandbox = sandbox }, args);

    /// <summary>Runs the binary against a stated host context.</summary>
    /// <param name="host">What the run reads from outside its arguments.</param>
    /// <param name="args">The arguments, without the executable name.</param>
    /// <returns>The run.</returns>
    internal static CliRun With(CliHost host, params string[] args)
    {
        using var diagnostics = new StringWriter();
        int exitCode = RendlioCli.Run(args, diagnostics, host);

        // Normalised because StringWriter uses the host's line ending and these assertions are read
        // on both platforms this repo gates on.
        return new CliRun(
            exitCode,
            diagnostics.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
