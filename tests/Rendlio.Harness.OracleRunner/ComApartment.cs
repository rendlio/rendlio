using System.Collections.Concurrent;
using System.Runtime.Versioning;

namespace Rendlio.Harness.OracleRunner;

/// <summary>
/// A single-threaded apartment that owns an Excel automation object for its whole life, and the
/// bounded wait that turns a hung COM call into a timeout.
/// </summary>
/// <remarks>
/// <para><strong>One thread owns the object, from creation to quit.</strong> Excel's automation
/// objects are apartment-threaded. Creating one on an MTA thread and then calling it from somewhere
/// else works only through COM's cross-apartment marshalling, whose correctness depends on a message
/// pump nobody in a console app runs deliberately — and Excel under automation is exactly where that
/// arrangement is known to surface as intermittent <c>RPC_E_*</c> failures rather than as a clean
/// error. So every call this project makes, including the create and the quit, is made from here.
/// The cost is one thread; the alternative is a class of failure that only appears on a rig nobody
/// can attach a debugger to at 3am.</para>
/// <para><strong>A hung call is abandoned, not aborted.</strong> .NET has no thread abort, and a COM
/// call blocked in another process would not observe one anyway. When
/// <see cref="TryRun(Action, TimeSpan, out Exception?)"/> times out, the apartment is left where it
/// is and the caller kills <c>EXCEL.EXE</c>; the blocked call then fails on its own with the server
/// gone, and the thread — a background one — dies with the process. A run continues on a fresh
/// apartment, which is what FS-13 §2.2 rule 1's "kill <c>EXCEL.EXE</c>, retry once" actually
/// requires.</para>
/// <para><strong>An abandoned apartment is never reused.</strong> <see cref="TryRun"/> refuses once
/// it has timed out, so the queued work of a hung apartment can never interleave with the fresh
/// one's — and a caller that forgot to restart gets a named failure instead of a call that silently
/// went to a dead Excel.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class ComApartment : IDisposable
{
    private readonly BlockingCollection<Action> _work = new();
    private readonly Thread _thread;
    private bool _abandoned;
    private bool _disposed;

    internal ComApartment()
    {
        _thread = new Thread(Pump)
        {
            IsBackground = true,
            Name = "oracle-com",
        };

        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>Whether a call has timed out, leaving this apartment unusable.</summary>
    internal bool IsAbandoned => _abandoned;

    /// <summary>
    /// Runs one piece of COM work on the apartment thread and waits for it.
    /// </summary>
    /// <param name="work">The call.</param>
    /// <param name="timeout">How long to wait before abandoning it.</param>
    /// <param name="error">What it threw, or null.</param>
    /// <returns><see langword="false"/> when it did not finish in time.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="work"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is not positive.</exception>
    internal bool TryRun(Action work, TimeSpan timeout, out Exception? error)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        error = null;
        if (_abandoned || _disposed)
        {
            error = new InvalidOperationException(
                "the COM apartment was abandoned after a timeout and must be replaced before it is "
                    + "called again");
            return false;
        }

        using var finished = new ManualResetEventSlim(initialState: false);
        Exception? thrown = null;

        _work.Add(() =>
        {
            try
            {
                work();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
            {
                thrown = ex;
            }
            finally
            {
                // Set unconditionally, and after the catch: a waiter that was told nothing would
                // wait the whole timeout for a call that had already returned.
                finished.Set();
            }
        });

        if (!finished.Wait(timeout))
        {
            _abandoned = true;
            return false;
        }

        error = thrown;
        return thrown is null;
    }

    /// <summary>
    /// Stops the pump. A hung apartment is simply left — the thread is a background one, so it
    /// cannot hold the process up, and the call it is blocked in belongs to a process that is about
    /// to be killed.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _work.CompleteAdding();
        }
        catch (ObjectDisposedException)
        {
        }

        if (!_abandoned && !_thread.Join(TimeSpan.FromSeconds(5)))
        {
            // Nothing to do about it, and nothing that needs doing: the thread is a background one.
            _abandoned = true;
        }

        _work.Dispose();
    }

    private void Pump()
    {
        try
        {
            foreach (Action work in _work.GetConsumingEnumerable())
            {
                work();
            }
        }
        catch (ObjectDisposedException)
        {
            // Disposed while blocked on the queue, which is the ordinary shutdown race.
        }
        catch (InvalidOperationException)
        {
            // CompleteAdding raced GetConsumingEnumerable. Same case.
        }
    }
}
