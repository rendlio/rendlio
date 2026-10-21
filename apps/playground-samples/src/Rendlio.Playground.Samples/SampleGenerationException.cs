namespace Rendlio.Playground.Samples;

/// <summary>
/// A refusal to produce a gallery. Every one of them is a release-blocking fact about the binary,
/// a fixture or the arguments — never a partial result.
/// </summary>
/// <remarks>
/// The tool writes into a staging directory and only publishes it once every sample has passed, so
/// throwing this leaves no half-built gallery behind for a later step to upload. A generator that
/// emitted three assets and one broken one would be worse than one that emitted nothing: the
/// missing sample is visible, the wrong one is not.
/// </remarks>
internal sealed class SampleGenerationException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What was refused, and why.</param>
    internal SampleGenerationException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What was refused, and why.</param>
    /// <param name="innerException">The underlying failure.</param>
    internal SampleGenerationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
