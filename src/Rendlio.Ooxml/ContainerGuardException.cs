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
        : base(
            new GuardFault(
                ResourceLimitRegistry.For(kind).WarningCode,
                WarningSeverity.Error,
                TerminalCondition.ResourceLimit,
                messageArgs ?? throw new ArgumentNullException(nameof(messageArgs))),
            SecurityWarnings.Messages)
    {
        Kind = kind;
    }

    /// <summary>The registry row that was breached.</summary>
    public LimitKind Kind { get; }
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
