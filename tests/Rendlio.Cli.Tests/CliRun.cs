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
    internal static CliHost Host { get; } = new(SandboxPolicy.Off, Today, static _ => null);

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
