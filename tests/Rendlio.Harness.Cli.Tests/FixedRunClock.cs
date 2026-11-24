namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The test double for <see cref="IRunClock"/>: a fixed UTC day and a fixed elapsed time.
/// </summary>
/// <remarks>
/// <para>FS-13 §4.1's budget and §4.2's waiver expiry are the only two things a harness run reads a
/// clock for, and both are properties of a whole run rather than of a moment inside it: the budget
/// is checked once, after both scoring legs, and the day is read once, before the comparison. So a
/// pair of constants is the whole double — there is nothing to advance, and a clock that could
/// advance would invite a row that depended on when inside the run it was read.</para>
/// <para>The default day is deliberately far from any expiry a row writes, so a test that forgot to
/// name one cannot pass because of where the calendar happened to be. The default elapsed time is
/// well inside §4.1's budget, so only the rows that mean to spend it do.</para>
/// </remarks>
/// <param name="Today">The UTC day the run is pretending to execute on.</param>
/// <param name="Elapsed">How long the run is pretending to have taken.</param>
internal sealed record FixedRunClock(DateOnly Today, TimeSpan Elapsed) : IRunClock
{
    /// <summary>A day no committed or synthetic waiver expires on either side of by accident.</summary>
    internal static readonly DateOnly DefaultDay = new(2026, 6, 15);

    /// <summary>A run comfortably inside FS-13 §4.1's ten-minute budget.</summary>
    internal static readonly TimeSpan DefaultElapsed = TimeSpan.FromMinutes(1);

    /// <summary>The default clock: <see cref="DefaultDay"/>, one minute elapsed.</summary>
    internal FixedRunClock()
        : this(DefaultDay, DefaultElapsed)
    {
    }

    /// <summary>The same day, with the run having taken longer.</summary>
    /// <param name="elapsed">How long.</param>
    /// <returns>The clock.</returns>
    internal static FixedRunClock After(TimeSpan elapsed) => new(DefaultDay, elapsed);

    /// <summary>A different day, inside the budget.</summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month.</param>
    /// <param name="day">The day.</param>
    /// <returns>The clock.</returns>
    internal static FixedRunClock On(int year, int month, int day) =>
        new(new DateOnly(year, month, day), DefaultElapsed);
}
