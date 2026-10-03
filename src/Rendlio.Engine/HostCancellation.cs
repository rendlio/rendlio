using Rendlio.Ooxml;

namespace Rendlio.Engine;

/// <summary>
/// The entry point's end of FS-12 §9: the <see cref="CancellationToken"/> a host trips to stop a
/// conversion, which <see cref="ResourceGovernor"/> takes as its host token and every stage,
/// guarded reader and native batch boundary observes from there.
/// </summary>
/// <remarks>
/// <para>§9 names three hosts — the CLI's Ctrl-C handler, a sidecar HTTP request abort (M5), and a
/// library caller (M4). The first is <see cref="ForConsoleInterrupt"/>; the other two hold a
/// <see cref="HostCancellation"/> and call <see cref="Cancel"/>, or skip this type entirely and
/// hand the governor a token they already have. Nothing here is required to run a conversion: it
/// exists so the console case is written once.</para>
/// <para>Why the console case is worth a type at all: the handler has to set
/// <see cref="ConsoleCancelEventArgs.Cancel"/> to <see langword="true"/>. Without it the runtime
/// tears the process down where it stands — mid-write, with a
/// <see cref="PartialOutputScope.PartialSuffix"/> temp file on disk and no report — which is
/// exactly the partial output FS-12 §10 exists to prevent. A handler that forgets one boolean
/// undoes the whole protocol, so the protocol owns the handler.</para>
/// <para>Cancellation is one-way and idempotent: a run that has been asked to stop cannot be
/// un-asked. <see cref="Cancel"/> is safe from any thread, which the console handler needs — it
/// runs on a thread of the runtime's choosing while the pipeline is inside a stage.</para>
/// </remarks>
public sealed class HostCancellation : IDisposable
{
    private readonly CancellationTokenSource _source = new();
    private readonly CancellationToken _token;
    private readonly IDisposable? _installation;
    private bool _disposed;

    /// <summary>
    /// Creates a cancellation with no signal source attached: the host trips it by calling
    /// <see cref="Cancel"/>. This is the sidecar and library shape (FS-12 §9, M4/M5).
    /// </summary>
    public HostCancellation()
        : this(null)
    {
    }

    private HostCancellation(Func<Action, IDisposable>? install)
    {
        // Captured now rather than read from the source on demand: a token read after the source
        // is disposed throws, and a caller that kept the token past the end of the run — a stage
        // still winding down, a governor being disposed — has to be able to read it.
        _token = _source.Token;
        _installation = install?.Invoke(Cancel);
    }

    /// <summary>
    /// The host token to hand to <see cref="ResourceGovernor"/> and every stage (FS-12 §9).
    /// </summary>
    /// <remarks>
    /// This is the token FS-12 §6 step (a) reads <em>first</em> and separately from the governor's
    /// linked one, so that a run stopped from here is reported as W8111 and a run stopped by the
    /// deadline is reported as W8109.
    /// </remarks>
    public CancellationToken Token => _token;

    /// <summary>Whether the run has been asked to stop.</summary>
    public bool IsCancellationRequested => _token.IsCancellationRequested;

    /// <summary>
    /// Creates a cancellation tripped by the console's interrupt keys (Ctrl-C, Ctrl-Break) — the
    /// CLI entry point of FS-12 §9.
    /// </summary>
    /// <returns>
    /// The cancellation, with the handler installed. Disposing it removes the handler; the token
    /// stays readable afterwards.
    /// </returns>
    /// <remarks>
    /// The interrupt is turned into a request to stop, not into a process exit: the run unwinds
    /// through the §10 protocol, its temp outputs are deleted, the compat report is written with
    /// <c>result.status = "resource-limit"</c> and the informational W8111, and the process ends
    /// with exit 4. A second interrupt does nothing further — FS-12 names no behaviour for one,
    /// and inventing an escalation that kills the process would reintroduce the partial output the
    /// first interrupt avoided.
    /// </remarks>
    public static HostCancellation ForConsoleInterrupt() => new(InstallConsoleInterrupt);

    /// <summary>
    /// Creates a cancellation tripped by an arbitrary signal source, for a test standing in for
    /// one: <paramref name="install"/> receives the action that requests cancellation and returns
    /// the handle that uninstalls it again.
    /// </summary>
    /// <param name="install">Installs the signal source and returns its uninstaller.</param>
    /// <returns>The cancellation, with the source installed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="install"/> is null.</exception>
    /// <remarks>
    /// The console's interrupt cannot be raised from inside a process, so
    /// <see cref="ForConsoleInterrupt"/> would otherwise be untestable in its entirety. This seam
    /// makes everything except the three-line console bridge testable, and the bridge is small
    /// enough to read.
    /// </remarks>
    internal static HostCancellation ForInterrupt(Func<Action, IDisposable> install)
    {
        ArgumentNullException.ThrowIfNull(install);
        return new HostCancellation(install);
    }

    private static ConsoleInterruptHandler InstallConsoleInterrupt(Action requestCancel)
    {
        ConsoleCancelEventHandler handler = (_, args) =>
        {
            args.Cancel = true;
            requestCancel();
        };

        Console.CancelKeyPress += handler;
        return new ConsoleInterruptHandler(handler);
    }

    /// <summary>
    /// Asks the run to stop. Safe from any thread, and idempotent — the second call and every
    /// call after the run has ended do nothing.
    /// </summary>
    public void Cancel()
    {
        try
        {
            _source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The run is already over — the token source went with it. An interrupt that arrives
            // in that window has nothing left to stop, and throwing out of a console handler
            // would be an unhandled exception on a runtime thread.
        }
    }

    /// <summary>
    /// Removes the signal source, if there is one, and releases the token source. The
    /// <see cref="Token"/> stays readable and keeps whatever state it ended the run in.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // Uninstalled before the source is released, so the window in which a late interrupt can
        // reach a disposed source is as small as it can be made. It cannot be closed — the
        // handler may already be running — which is why Cancel absorbs the disposal.
        _installation?.Dispose();
        _source.Dispose();
    }

    private sealed class ConsoleInterruptHandler(ConsoleCancelEventHandler handler) : IDisposable
    {
        public void Dispose() => Console.CancelKeyPress -= handler;
    }
}
