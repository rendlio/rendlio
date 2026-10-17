namespace Rendlio.Playground.Telemetry;

/// <summary>
/// A hard ceiling on how many distinct values one label will ever carry in this process.
/// </summary>
/// <remarks>
/// <para>The second half of FS-16 §9's "cardinality is bounded", and the half a pattern cannot give.
/// <see cref="PlaygroundLabelValues.IsFeatureId"/> bounds the SHAPE of a value; this bounds the
/// NUMBER of them. They catch different faults: the pattern catches a label built from something
/// that is not an id at all, and this catches an id-shaped value that varies per conversion — a CLI
/// that appended a job id to a registry id would pass the pattern on every job and add a series on
/// every job.</para>
/// <para><b>First-come, and deliberately not an eviction policy.</b> Once the ceiling is reached
/// nothing new is admitted; the values already being published keep being published. An LRU would
/// make a series appear and disappear under load, which is worse than a series that is missing:
/// a gap in a chart is legible, a chart that silently re-scopes itself is not. The
/// <see cref="Admitted"/> count is what tells an operator which of the two happened, and
/// <see cref="PlaygroundMeter"/> logs the first refusal.</para>
/// <para>Thread-safe: the API and the worker both record from many threads, and a
/// <see cref="HashSet{T}"/> torn by a concurrent add would be a corruption bug in the telemetry
/// path — the last place anyone looks.</para>
/// </remarks>
public sealed class CardinalityGuard
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly int _ceiling;

    /// <summary>Creates a guard.</summary>
    /// <param name="ceiling">How many distinct values to admit.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ceiling"/> is not positive.</exception>
    public CardinalityGuard(int ceiling)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ceiling, 0);
        _ceiling = ceiling;
    }

    /// <summary>How many distinct values have been admitted so far.</summary>
    public int Admitted
    {
        get
        {
            lock (_gate)
            {
                return _seen.Count;
            }
        }
    }

    /// <summary>Whether the ceiling has been reached.</summary>
    public bool IsFull => Admitted >= _ceiling;

    /// <summary>
    /// Admits a value, or refuses it because the ceiling is reached.
    /// </summary>
    /// <param name="value">The label value. Already shape-checked by the caller.</param>
    /// <returns>
    /// <see langword="true"/> if the value may be published — either it is already known, or there
    /// was room for it.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public bool Admit(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        lock (_gate)
        {
            if (_seen.Contains(value))
            {
                return true;
            }

            if (_seen.Count >= _ceiling)
            {
                return false;
            }

            _seen.Add(value);
            return true;
        }
    }
}
