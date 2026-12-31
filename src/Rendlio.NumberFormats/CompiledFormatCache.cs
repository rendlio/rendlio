using System.Collections.Concurrent;

namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §5's compile memo key: <c>(formatCode, culture.Bcp47, date1904, strictDates)</c>. The palette is
/// workbook-constant and the cache lives for one conversion, so it does not enter the key.
/// </summary>
/// <param name="FormatCode">The format code, compared ordinally.</param>
/// <param name="CultureTag">The engine culture's BCP-47 tag.</param>
/// <param name="Date1904">The workbook's date system.</param>
/// <param name="StrictDates">Whether the workbook is a strict one, whose first days are other dates (§10.1 rule 8).</param>
internal readonly record struct CompiledFormatKey(string FormatCode, string CultureTag, bool Date1904, bool StrictDates = false);

/// <summary>
/// FS-02 §5's compiled-format memo: a <see cref="ConcurrentDictionary{TKey, TValue}"/> capped at
/// <see cref="NumberFormatLimits.CompiledFormatCacheCapacity"/> entries with least-recently-used
/// eviction. Hostile files can carry thousands of distinct custom formats, and eviction is silent.
/// </summary>
/// <remarks>
/// <para><b>Eviction cannot change what is rendered or reported.</b> A compiled program is a pure
/// function of the key, so a recompile after an eviction returns the same program with the same
/// diagnostics; and the caller's already-reported set is per conversion and never evicted, so a
/// recompile re-reports nothing (§5 "Caching vs diagnostics"). That is what makes the capacity
/// output-neutral, and it is the premise of FS-12 §5's no-override ruling.</para>
/// <para><b>Reads are lock-free; only insertion takes the gate.</b> The engine is called once per
/// rendered cell occurrence, so a lock on the hit path would serialise the render loop; insertions
/// are bounded by the number of <em>distinct</em> codes, which is small next to the cell count.
/// Recency is a monotonic counter written per access rather than a linked list, so a hit needs no
/// exclusive access.</para>
/// <para><b>Eviction removes a batch, not one entry.</b> Choosing the least-recently-used entries
/// means ordering the live set, which is O(n log n); doing that once per insertion past the cap
/// would make a workbook with a hundred thousand distinct codes quadratic. Each pass therefore
/// drops the capacity's overflow plus a slack of <see cref="SlackDivisor"/>th of the capacity, so
/// the next pass is that many insertions away. The entries dropped are still the least recently
/// used ones, and since eviction is output-neutral the batch size is not observable.</para>
/// </remarks>
internal sealed class CompiledFormatCache
{
    /// <summary>How much of the capacity each eviction pass frees beyond the overflow.</summary>
    private const int SlackDivisor = 64;

    private readonly ConcurrentDictionary<CompiledFormatKey, Entry> _entries = new();
    private readonly object _evictionGate = new();
    private readonly int _capacity;
    private readonly int _slack;
    private long _clock;
    private int _count;

    /// <summary>Creates a cache.</summary>
    /// <param name="capacity">
    /// The entry cap; defaults to <see cref="NumberFormatLimits.CompiledFormatCacheCapacity"/>.
    /// Tests use a smaller one so eviction is reachable without ten thousand compiles.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is not positive.</exception>
    internal CompiledFormatCache(int capacity = NumberFormatLimits.CompiledFormatCacheCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _capacity = capacity;
        _slack = Math.Max(1, capacity / SlackDivisor);
    }

    /// <summary>How many programs are memoised. Never above the capacity once an insertion returns.</summary>
    internal int Count => Volatile.Read(ref _count);

    /// <summary>Looks a key up, marking the entry as just used.</summary>
    /// <param name="key">The key.</param>
    /// <param name="format">The memoised program.</param>
    /// <returns>Whether the key was memoised.</returns>
    internal bool TryGet(in CompiledFormatKey key, out CompiledFormat format)
    {
        if (_entries.TryGetValue(key, out Entry? entry))
        {
            entry.Touch(NextStamp());
            format = entry.Format;
            return true;
        }

        format = null!;
        return false;
    }

    /// <summary>
    /// Memoises a program, or returns the one another thread got there first with. Compilation is
    /// pure, so two threads racing the same key produce equal programs and either may be kept; the
    /// winner is returned so every caller of one key shares one instance.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="format">The program this thread compiled.</param>
    /// <returns>The memoised program.</returns>
    internal CompiledFormat Add(in CompiledFormatKey key, CompiledFormat format)
    {
        var candidate = new Entry(format, NextStamp());
        Entry winner = _entries.GetOrAdd(key, candidate);
        if (!ReferenceEquals(winner, candidate))
        {
            winner.Touch(NextStamp());
            return winner.Format;
        }

        Interlocked.Increment(ref _count);
        Evict();
        return winner.Format;
    }

    private long NextStamp() => Interlocked.Increment(ref _clock);

    private void Evict()
    {
        if (Volatile.Read(ref _count) <= _capacity)
        {
            return;
        }

        lock (_evictionGate)
        {
            if (Volatile.Read(ref _count) <= _capacity)
            {
                return;
            }

            // ToArray, not a collection expression: the dictionary's own snapshot takes every
            // bucket lock, while a copy into a pre-sized array races an insertion on another
            // thread and throws once the count it measured is already stale.
            KeyValuePair<CompiledFormatKey, Entry>[] snapshot = _entries.ToArray();
            int target = Math.Min(snapshot.Length, snapshot.Length - _capacity + _slack);
            if (target <= 0)
            {
                return;
            }

            // The stamps are frozen into their own key array BEFORE ordering, and that is not a
            // micro-optimisation. The hit path is deliberately lock-free, so `Touch` writes
            // `Entry.Stamp` from other threads while this pass runs; a comparison that read the
            // live field would be inconsistent between calls — including `compare(x, x) != 0`,
            // which introsort performs after swapping the pivot to `hi - 1`. `Array.Sort` treats
            // that as a bad comparer, walks its partition loop past the end of the span, and
            // surfaces it as `ArgumentException`: one cache hit landing inside one eviction pass
            // would abort the conversion. One read per entry removes the window entirely, and the
            // LRU order is the same order those reads describe.
            long[] stamps = Array.ConvertAll(snapshot, static entry => entry.Value.Stamp);
            Array.Sort(stamps, snapshot);
            for (int index = 0; index < target; index++)
            {
                if (_entries.TryRemove(snapshot[index].Key, out _))
                {
                    Interlocked.Decrement(ref _count);
                }
            }
        }
    }

    private sealed class Entry
    {
        private long _stamp;

        internal Entry(CompiledFormat format, long stamp)
        {
            Format = format;
            _stamp = stamp;
        }

        internal CompiledFormat Format { get; }

        internal long Stamp => Volatile.Read(ref _stamp);

        internal void Touch(long stamp) => Volatile.Write(ref _stamp, stamp);
    }
}
