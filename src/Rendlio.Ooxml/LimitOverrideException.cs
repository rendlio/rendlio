using System.Globalization;

namespace Rendlio.Ooxml;

/// <summary>
/// An FS-12 §5 override could not be read — a <c>RENDLIO_MAX_*</c> variable or the CLI flag that
/// outranks it. §5 classes this as a usage error, exit 3 — the host misconfigured the run, so it
/// is not a compat-report warning about the workbook and carries no W-code.
/// </summary>
public sealed class LimitOverrideException : Exception
{
    /// <summary>Initializes a new instance with a default message.</summary>
    public LimitOverrideException()
        : base("A RENDLIO_MAX_* override could not be read.")
    {
    }

    /// <summary>Initializes a new instance with the given message.</summary>
    /// <param name="message">Which variable is wrong and what it should hold.</param>
    public LimitOverrideException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with the given message and inner exception.</summary>
    /// <param name="message">Which variable is wrong and what it should hold.</param>
    /// <param name="innerException">The underlying failure.</param>
    public LimitOverrideException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The override is not a positive base-10 integer.</summary>
    /// <param name="variable">The environment variable, or the CLI flag that outranks it.</param>
    /// <param name="value">The value it was set to.</param>
    /// <returns>The exception, ready to throw.</returns>
    public static LimitOverrideException Unparseable(string variable, string value) => new(
        string.Format(
            CultureInfo.InvariantCulture,
            "{0} is set to '{1}'; it must be a positive whole number of {2}.",
            variable,
            value,
            UnitOf(variable)));

    /// <summary>The override parses but is larger than the limit's type can hold.</summary>
    /// <param name="variable">The environment variable, or the CLI flag that outranks it.</param>
    /// <param name="value">The value it was set to.</param>
    /// <param name="maximum">The largest value this limit accepts.</param>
    /// <returns>The exception, ready to throw.</returns>
    public static LimitOverrideException OutOfRange(string variable, string value, long maximum) => new(
        string.Format(
            CultureInfo.InvariantCulture,
            "{0} is set to '{1}'; the largest value this limit accepts is {2}.",
            variable,
            value,
            maximum));

    private static string UnitOf(string variable) => variable switch
    {
        "RENDLIO_TIMEOUT" => "seconds",
        "RENDLIO_MAX_FILE_SIZE" or "RENDLIO_MAX_UNCOMPRESSED_TOTAL"
            or "RENDLIO_MAX_ENTRY_UNCOMPRESSED" or "RENDLIO_MAX_MEMORY" => "bytes",

        // The one row FS-12 §5 gives a flag as well as a variable, and the two are not in the
        // same unit: RENDLIO_MAX_MEMORY counts bytes, --max-memory counts megabytes (FS-10 §2).
        // A message that named the wrong one would send an operator to multiply by 1,048,576
        // again after already having done it.
        ResourceLimits.MaxMemoryFlag => "megabytes",

        // --timeout and RENDLIO_TIMEOUT do agree on their unit, so this row adds no conversion —
        // it adds the flag spelling, which the switch above matches on. Without it an operator who
        // mistyped the flag is told to pass "a positive whole number of units".
        ResourceLimits.TimeoutFlag => "seconds",
        _ => "units",
    };
}
