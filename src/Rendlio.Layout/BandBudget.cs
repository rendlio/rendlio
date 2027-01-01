namespace Rendlio.Layout;

/// <summary>What is left of a number of gradient bands that several takers share.</summary>
/// <param name="left">How many there are at first.</param>
internal sealed class BandBudget(int left)
{
    /// <summary>How many are left; never below nought.</summary>
    internal int Left { get; private set; } = left;

    /// <summary>Takes some, or all that are left.</summary>
    /// <param name="count">How many are used.</param>
    internal void Take(long count) => Left = count >= Left ? 0 : Left - (int)count;
}
