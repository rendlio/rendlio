namespace Rendlio.Ooxml;

/// <summary>
/// The periodic half of the FS-12 §6 checkpoint cadence: a counter that takes one
/// <see cref="ResourceGovernor.Checkpoint(PipelineStage)"/> every <see cref="Interval"/> units of
/// work. §6 item 2 asks for one every 1,000 rows in worksheet parsing and in layout row
/// processing; item 3 asks for one every 10,000 sharedStrings/styles entries.
/// </summary>
/// <remarks>
/// <para>The cadence is a primitive rather than a habit each stage is trusted to keep, for the
/// same reason FS-12 §10's write protocol is: an inlined counter is four lines of arithmetic that
/// a stage can get subtly wrong — resetting on the wrong side of the comparison, counting cells
/// instead of rows, or forgetting the counter on an early-return path — and the symptom is not a
/// failing test but a deadline that arrives late. <see cref="GuardedXmlReader"/> keeps its own
/// counter because it predates this type and its interval is the one FS-12 names for XML nodes
/// specifically; nothing else needs to.</para>
/// <para>Not thread-safe, and deliberately not: one counter belongs to one loop on one thread.
/// A counter shared across threads would race its own reset and check late.</para>
/// <para>Determinism: the counter is a function of units counted, never of elapsed time, so the
/// <em>positions</em> at which a run checkpoints do not vary between runs (FS-00 §3 R4). What a
/// checkpoint then measures is time and memory, which is why a checkpoint can only ever end a
/// run — it never changes the output of one that completes.</para>
/// </remarks>
public sealed class CheckpointCounter
{
    private readonly ResourceGovernor _governor;
    private readonly PipelineStage _stage;
    private readonly int _interval;
    private int _sinceCheckpoint;

    private CheckpointCounter(ResourceGovernor governor, PipelineStage stage, int interval)
    {
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, 1);

        _governor = governor;
        _stage = stage;
        _interval = interval;
    }

    /// <summary>The stage the checkpoints are attributed to.</summary>
    public PipelineStage Stage => _stage;

    /// <summary>Units of work between two checkpoints.</summary>
    public int Interval => _interval;

    /// <summary>Units counted since the last checkpoint this counter took.</summary>
    public int Pending => _sinceCheckpoint;

    /// <summary>
    /// A counter on the row cadence of FS-12 §6 item 2 —
    /// <see cref="ResourceGovernor.RowCheckpointInterval"/> rows between checkpoints.
    /// </summary>
    /// <param name="governor">The run's governor.</param>
    /// <param name="stage">
    /// The stage counting rows: <see cref="PipelineStage.Parse"/> for worksheet parsing,
    /// <see cref="PipelineStage.Layout"/> for layout row processing — the two §6 item 2 names.
    /// </param>
    /// <returns>The counter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="governor"/> is null.</exception>
    public static CheckpointCounter PerRow(ResourceGovernor governor, PipelineStage stage) =>
        new(governor, stage, ResourceGovernor.RowCheckpointInterval);

    /// <summary>
    /// A counter on the entry cadence of FS-12 §6 item 3 —
    /// <see cref="ResourceGovernor.EntryCheckpointInterval"/> entries between checkpoints, for
    /// sharedStrings and styles parsing.
    /// </summary>
    /// <param name="governor">The run's governor.</param>
    /// <param name="stage">The stage counting entries.</param>
    /// <returns>The counter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="governor"/> is null.</exception>
    public static CheckpointCounter PerEntry(ResourceGovernor governor, PipelineStage stage) =>
        new(governor, stage, ResourceGovernor.EntryCheckpointInterval);

    /// <summary>
    /// A counter on an explicit interval, for a loop FS-12 §6 does not name a cadence for.
    /// </summary>
    /// <param name="governor">The run's governor.</param>
    /// <param name="stage">The stage the checkpoints are attributed to.</param>
    /// <param name="interval">Units of work between checkpoints. At least 1.</param>
    /// <returns>The counter.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="governor"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is less than 1.</exception>
    public static CheckpointCounter Every(ResourceGovernor governor, PipelineStage stage, int interval) =>
        new(governor, stage, interval);

    /// <summary>
    /// Counts one unit of work, and checkpoints when <see cref="Interval"/> of them have gone by.
    /// </summary>
    /// <exception cref="OperationCanceledException">The host cancelled the run (FS-12 §9, W8111).</exception>
    /// <exception cref="ResourceLimitException">The deadline (§8, W8109) or the memory cap (§7, W8110) was passed.</exception>
    /// <exception cref="ObjectDisposedException">The governor has been disposed.</exception>
    public void Advance()
    {
        // The unit is counted before the check, so the first checkpoint lands on the Interval-th
        // unit rather than the first: a checkpoint before any work has been done duplicates the
        // stage-entry checkpoint of §6 item 1.
        if (++_sinceCheckpoint < _interval)
        {
            return;
        }

        _sinceCheckpoint = 0;
        _governor.Checkpoint(_stage);
    }
}
