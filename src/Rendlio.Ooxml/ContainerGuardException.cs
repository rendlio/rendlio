using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Base of the two ways a guard stops a conversion (FS-12 §5): a quantitative breach
/// (<see cref="ResourceLimitException"/>, exit 4) and structural hostility
/// (<see cref="InvalidContainerException"/>, exit 3). Callers that only need to run the
/// no-partial-output protocol and write the report catch this type; callers that need to
/// distinguish the two outcomes read <see cref="GuardFault.Terminal"/>.
/// </summary>
public abstract class ContainerGuardException : Exception
{
    private protected ContainerGuardException(GuardFault fault, WarningMessageTable messages)
        : base(Describe(fault, messages))
    {
        Fault = fault;
    }

    /// <summary>What was refused, in reportable form.</summary>
    public GuardFault Fault { get; }

    private static string Describe(GuardFault fault, WarningMessageTable messages)
    {
        ArgumentNullException.ThrowIfNull(fault);
        return fault.Format(messages);
    }
}

/// <summary>
/// A quantitative limit from the FS-12 §5 registry was breached: result
/// <c>resource-limit</c>, exit 4, outputs deleted (FS-12 §10).
/// </summary>
public sealed class ResourceLimitException : ContainerGuardException
{
    /// <summary>Creates the exception for a breached limit.</summary>
    /// <param name="kind">Which registry row was breached.</param>
    /// <param name="messageArgs">Arguments for the row's warning template, in template order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="messageArgs"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a declared value.</exception>
    public ResourceLimitException(LimitKind kind, params object?[] messageArgs)
        : this(location: null, kind, messageArgs)
    {
    }

    private ResourceLimitException(ReportLocation? location, LimitKind kind, object?[] messageArgs)
        : base(
            new GuardFault(
                ResourceLimitRegistry.For(kind).WarningCode,
                WarningSeverity.Error,
                TerminalCondition.ResourceLimit,
                messageArgs ?? throw new ArgumentNullException(nameof(messageArgs)))
            {
                Location = location,
            },
            SecurityWarnings.Messages)
    {
        Kind = kind;
    }

    /// <summary>The registry row that was breached.</summary>
    public LimitKind Kind { get; }

    /// <summary>Creates the exception for a limit breached by one place of the workbook.</summary>
    /// <param name="location">What the quantity was counted over, or <see langword="null"/> where nobody can say.</param>
    /// <param name="kind">Which registry row was breached.</param>
    /// <param name="messageArgs">Arguments for the row's warning template, in template order.</param>
    /// <returns>The exception, ready to throw.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="messageArgs"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a declared value.</exception>
    public static ResourceLimitException At(ReportLocation? location, LimitKind kind, params object?[] messageArgs) =>
        new(location, kind, messageArgs);

    /// <summary>
    /// Creates the exception for a breached wall-clock deadline (FS-12 §8, W8109). The only
    /// place the deadline's seconds are spelled: the same W8109 is raised cooperatively by
    /// <see cref="ResourceGovernor.Checkpoint(PipelineStage)"/> and by the top-level handler
    /// that classifies a watchdog cancellation (FS-12 §8 item 2, §10.4), and one code must not
    /// read two ways depending on which noticed.
    /// </summary>
    /// <param name="timeout">The configured deadline.</param>
    /// <returns>The exception, ready to throw — or to read <see cref="ContainerGuardException.Fault"/> from.</returns>
    public static ResourceLimitException Timeout(TimeSpan timeout) =>
        new(LimitKind.Timeout, timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture));
}

/// <summary>
/// The container is structurally hostile or is not a workbook at all: result
/// <c>invalid-input</c>, exit 3 (FS-12 §5, FS-01 §1.1). These rejections are not tunable —
/// no environment variable makes a traversal name or a DOCTYPE acceptable.
/// </summary>
public sealed class InvalidContainerException : ContainerGuardException
{
    /// <summary>Creates the exception for a structural rejection.</summary>
    /// <param name="code">The FS-12 or FS-01 warning code.</param>
    /// <param name="messages">The table owning <paramref name="code"/>.</param>
    /// <param name="messageArgs">Arguments for the template, in template order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> or <paramref name="messageArgs"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="messages"/> does not know <paramref name="code"/>.</exception>
    public InvalidContainerException(string code, WarningMessageTable messages, params object?[] messageArgs)
        : base(
            new GuardFault(
                code,
                WarningSeverity.Error,
                TerminalCondition.InvalidInput,
                messageArgs ?? throw new ArgumentNullException(nameof(messageArgs))),
            messages)
    {
    }

    /// <summary>Creates the exception for an FS-12 structural rejection.</summary>
    /// <param name="code">One of the <see cref="SecurityWarnings"/> codes.</param>
    /// <param name="messageArgs">Arguments for the template, in template order.</param>
    /// <returns>The exception, ready to throw.</returns>
    public static InvalidContainerException Security(string code, params object?[] messageArgs) =>
        new(code, SecurityWarnings.Messages, messageArgs);

    /// <summary>Creates the exception for an FS-01 §1.1 file-identity rejection.</summary>
    /// <param name="code">One of the <see cref="ParseWarnings"/> codes.</param>
    /// <param name="messageArgs">Arguments for the template, in template order.</param>
    /// <returns>The exception, ready to throw.</returns>
    public static InvalidContainerException Identity(string code, params object?[] messageArgs) =>
        new(code, ParseWarnings.Messages, messageArgs);
}
