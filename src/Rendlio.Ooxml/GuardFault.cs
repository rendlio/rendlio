using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// What a guard refused, in the form the compat report needs: a warning code, its template
/// arguments, the severity, and the terminal condition the run ends with. FS-12 §10.4 requires
/// the report to survive a rejection and name the cause, so the cause travels as data rather
/// than as a message string that only a human could read.
/// </summary>
/// <param name="Code">The FS-12 (or FS-01 §1.1) warning code.</param>
/// <param name="Severity">Severity as the owning FS table declares it.</param>
/// <param name="Terminal">The run outcome: <see cref="TerminalCondition.InvalidInput"/> (exit 3)
/// for structural hostility, <see cref="TerminalCondition.ResourceLimit"/> (exit 4) for a
/// quantitative breach — the split FS-12 §5 draws.</param>
/// <param name="MessageArgs">Template arguments in template order.</param>
public sealed record GuardFault(
    string Code,
    WarningSeverity Severity,
    TerminalCondition Terminal,
    IReadOnlyList<object?> MessageArgs)
{
    /// <summary>
    /// What the refused quantity was counted over, or <see langword="null"/> where it is the whole file. A page
    /// count belongs to a rectangle of one sheet, and that rectangle is what shows the reader the stray cell
    /// behind it.
    /// </summary>
    public ReportLocation? Location { get; init; }

    /// <summary>The exit code this fault ends the run with (FS-00 §8).</summary>
    public int ExitCode => Terminal switch
    {
        TerminalCondition.InvalidInput => ReportStatus.InvalidInput.ToExitCode(),
        TerminalCondition.ResourceLimit => ReportStatus.ResourceLimit.ToExitCode(),
        TerminalCondition.InternalError => ReportStatus.Error.ToExitCode(),
        TerminalCondition.None => ReportStatus.Success.ToExitCode(),
        _ => throw new InvalidOperationException($"Unhandled terminal condition '{Terminal}'."),
    };

    /// <summary>
    /// Records this fault as a warning, at its <see cref="Location"/>. Container faults have none: they are
    /// workbook-wide, and the part name, where there is one, is already inside the message template.
    /// </summary>
    /// <param name="builder">The run accumulator.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    /// <exception cref="ArgumentException">The composed message table does not know <see cref="Code"/>.</exception>
    public void Report(ReportBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Warn(Code, Severity, MessageArgs, Location);
    }

    /// <summary>Formats the fault against a table, for an exception message.</summary>
    /// <param name="messages">The table owning <see cref="Code"/>.</param>
    /// <returns>The formatted message.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> is null.</exception>
    /// <exception cref="ArgumentException">The table does not know <see cref="Code"/>.</exception>
    public string Format(WarningMessageTable messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return Code + ": " + messages.Format(Code, MessageArgs);
    }
}
