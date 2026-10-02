namespace Rendlio.Engine;

/// <summary>
/// The bounded retry FS-12 §10 wraps around every file operation of the no-partial-output
/// protocol. A rename or a delete can be refused for a reason that is not about the operation
/// at all: on Windows <c>MoveFileEx</c> with <c>MOVEFILE_REPLACE_EXISTING</c> returns
/// <c>ERROR_ACCESS_DENIED</c> for as long as any process holds the <em>destination</em> open
/// without <c>FILE_SHARE_DELETE</c> — which is what a real-time scanner does to the file the run
/// has just written, and what an open viewer or a sync client does to the previous output. A
/// single attempt therefore cannot keep §10.2's promise that a re-run replaces its own previous
/// output, so the protocol makes a few more.
/// </summary>
/// <remarks>
/// <para>The attempt count and the backoff are FS-12's documented fallback, not a settled rule:
/// §10 legislates the protocol and says nothing about its timing. Recorded as FS-12 OPEN-10,
/// together with the question of whether a locked destination deserves a W-code of its own.</para>
/// <para>Deliberately not a general-purpose retry helper. It keeps no state between operations,
/// it reads no clock — waiting is not measuring — and it cannot reach a single byte of output, so
/// the determinism rule of FS-00 §3 R4 is untouched: a run either produces the same bytes a
/// little later, or fails exactly as it failed before.</para>
/// </remarks>
internal sealed class TransientLockRetry
{
    /// <summary>FS-12 §10's published retry count: attempts made after the first refusal.</summary>
    internal const int DefaultRetries = 4;

    private readonly int _retries;
    private readonly TimeSpan _firstDelay;
    private readonly Action<TimeSpan> _wait;

    /// <summary>Creates a retry.</summary>
    /// <param name="retries">
    /// How many times a transient-looking refusal is waited out and tried again. Zero retries
    /// leaves the single attempt the protocol had before.
    /// </param>
    /// <param name="firstDelay">The wait before the first retry. Every subsequent wait doubles it.</param>
    /// <param name="wait">
    /// Blocks for the requested span. The seam a test replaces so the schedule can be asserted
    /// without being lived through, and the reason nothing here has to read a clock.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="wait"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="retries"/> or <paramref name="firstDelay"/> is negative.</exception>
    internal TransientLockRetry(int retries, TimeSpan firstDelay, Action<TimeSpan> wait)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(retries);
        ArgumentOutOfRangeException.ThrowIfLessThan(firstDelay, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(wait);

        _retries = retries;
        _firstDelay = firstDelay;
        _wait = wait;
    }

    /// <summary>
    /// FS-12 §10's published schedule: <see cref="DefaultRetries"/> retries starting at
    /// <see cref="DefaultFirstDelay"/> and doubling, so at most
    /// <see cref="DefaultTotalDelay"/> of added wait per refused operation.
    /// </summary>
    internal static TransientLockRetry Default { get; } =
        new(DefaultRetries, DefaultFirstDelay, Thread.Sleep);

    /// <summary>FS-12 §10's published first backoff.</summary>
    internal static TimeSpan DefaultFirstDelay => TimeSpan.FromMilliseconds(10);

    /// <summary>
    /// What <see cref="Default"/> can add to one refused operation: the whole doubling schedule.
    /// Published because it is the number a caller has to be able to reason about — §10.3's
    /// cleanup pays it once per temp file it cannot delete. Derived rather than written out, so
    /// it cannot drift from the two values above.
    /// </summary>
    internal static TimeSpan DefaultTotalDelay { get; } = SumSchedule(DefaultRetries, DefaultFirstDelay);

    /// <summary>
    /// Runs <paramref name="operation"/>, waiting and trying again while the refusal looks like a
    /// lock rather than a verdict.
    /// </summary>
    /// <param name="operation">The file operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is null.</exception>
    /// <remarks>
    /// The last attempt is unguarded, so a refusal that outlives the budget reaches the caller as
    /// itself: a held destination, a read-only file and a directory in the way of an output are
    /// one exception type to managed code, and §10.2's contract is that exception unchanged. The
    /// price is that the two permanent cases pay the whole budget before failing as they already
    /// did.
    /// </remarks>
    internal void Run(Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        TimeSpan delay = _firstDelay;
        for (int retriesLeft = _retries; retriesLeft > 0; retriesLeft--)
        {
            try
            {
                operation();
                return;
            }
            catch (Exception exception) when (MayBeALock(exception))
            {
                _wait(delay);
                delay += delay;
            }
        }

        operation();
    }

    /// <summary>The whole backoff schedule, summed.</summary>
    /// <param name="retries">Retry count.</param>
    /// <param name="firstDelay">The first wait; each subsequent one doubles it.</param>
    /// <returns>The total wait a fully exhausted budget adds.</returns>
    private static TimeSpan SumSchedule(int retries, TimeSpan firstDelay)
    {
        TimeSpan total = TimeSpan.Zero;
        TimeSpan delay = firstDelay;
        for (int retry = 0; retry < retries; retry++)
        {
            total += delay;
            delay += delay;
        }

        return total;
    }

    private static bool MayBeALock(Exception exception) => exception switch
    {
        // ERROR_ACCESS_DENIED from MoveFileEx while the destination is held open, and the same
        // refusal File.Delete gets for a leftover a scanner has not finished with. It is also
        // what a read-only file and a directory in the way produce, and managed code cannot tell
        // the three apart — so those two are retried pointlessly rather than the real case being
        // missed, which is the trade §1.4 asks for.
        UnauthorizedAccessException => true,

        // Not about a lock, and no amount of waiting changes any of them: a missing source is
        // the half-promoted-set path of §10.2 (OPEN-9), a missing directory is the caller
        // contract Write documents, and a path never gets shorter. Matched before the IOException
        // arm below, which every one of them derives from.
        FileNotFoundException or DirectoryNotFoundException or PathTooLongException => false,

        // A sharing violation — ERROR_SHARING_VIOLATION, on either side of the rename — is the
        // same transient cause reaching managed code through a different HRESULT. Excluding it
        // would leave the defect reachable by the platform's choice of error code.
        IOException => true,

        _ => false,
    };
}
