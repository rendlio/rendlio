namespace Rendlio.Ir;

/// <summary>
/// Thrown when IR JSON cannot be read, or when a document cannot be written canonically
/// (for example a non-finite coordinate). IR problems are engine bugs, never warnings —
/// FS-08 has no warning codes and the CLI maps these to exit 5 (FS-00 §8, §10).
/// </summary>
public sealed class IrFormatException : Exception
{
    /// <summary>Initializes a new instance with a default message.</summary>
    public IrFormatException()
        : base("The IR document is malformed.")
    {
    }

    /// <summary>Initializes a new instance with the given message.</summary>
    /// <param name="message">What is wrong, including the JSON path when known.</param>
    public IrFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with the given message and inner exception.</summary>
    /// <param name="message">What is wrong, including the JSON path when known.</param>
    /// <param name="innerException">The underlying failure.</param>
    public IrFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
