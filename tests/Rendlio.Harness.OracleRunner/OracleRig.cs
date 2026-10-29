using Rendlio.Harness.Cli;

namespace Rendlio.Harness.OracleRunner;

/// <summary>What one export attempt did.</summary>
internal enum ExportOutcome
{
    /// <summary>Excel wrote the PDF.</summary>
    Exported,

    /// <summary>The attempt ran past its timeout — FS-13 §2.2 rule 1's retry trigger.</summary>
    TimedOut,

    /// <summary>Excel refused, or COM threw. Not retried: §2.2 rule 1 retries a hang, not a refusal.</summary>
    Failed,
}

/// <summary>One attempt at exporting one workbook.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Detail">
/// The COM failure on one line, or how long the attempt was given. This is the <c>{comError}</c> of
/// FS-13's HRN001, so it is written for someone reading a CI log rather than a stack trace.
/// </param>
internal sealed record ExportAttempt(ExportOutcome Outcome, string Detail)
{
    /// <summary>An attempt that produced the PDF.</summary>
    internal static ExportAttempt Exported { get; } = new(ExportOutcome.Exported, string.Empty);
}

/// <summary>
/// The machine facts every <c>oracle.json</c> sidecar records — read once per run, not once per file.
/// </summary>
/// <param name="Build">The Excel build the exports are attributed to (FS-13 §2.2 rule 3).</param>
/// <param name="Machine">The rig, as <c>docs/ops/oracle-rig.md</c> §1 registers it.</param>
/// <param name="FontListHash"><see cref="OracleHashes.FontList"/> over the installed families (§2.5).</param>
/// <param name="ResolvedPaletteHash"><see cref="OracleHashes.ResolvedPalette"/> over the live system colours (§2.1).</param>
/// <remarks>
/// Once per run because these are properties of the machine, and a rig whose fonts or theme changed
/// mid-run has invalidated the run rather than produced two kinds of baseline. §2.1's run profile
/// forbids anyone touching the machine while a run executes; this record is the shape of that
/// assumption.
/// </remarks>
internal sealed record RigState(
    string Build,
    string Machine,
    string FontListHash,
    string ResolvedPaletteHash);

/// <summary>
/// The whole Excel edge of FS-13 §2.2, behind one seam.
/// </summary>
/// <remarks>
/// <para><strong>This interface is the platform boundary.</strong> Everything on the far side of it
/// is late-bound COM against a licensed desktop Excel on Windows (ADR-013), which CI cannot run and
/// this worktree cannot either. Everything on this side — the retry state machine, the sidecar, the
/// §2.3 destination — is ordinary code that a test drives against a fake, on either operating
/// system. The line is drawn here rather than further in so that the part which can be tested is
/// as large as it can be: the only thing that has to wait for the rig is "does Excel print this
/// workbook", which no amount of structure could have answered anyway.</para>
/// <para><strong>Disposal reaps the process.</strong> An Excel left holding a workbook handle blocks
/// the next run, and in a git worktree blocks the worktree being removed at all.</para>
/// </remarks>
internal interface IOracleRig : IDisposable
{
    /// <summary>The machine facts every sidecar this run writes will carry.</summary>
    public RigState State { get; }

    /// <summary>
    /// Opens one workbook with FS-13 §2.2's pinned arguments and exports it to PDF with §2.2's
    /// pinned <c>ExportAsFixedFormat</c> arguments, then closes it without saving.
    /// </summary>
    /// <param name="workbookPath">Absolute path of the workbook.</param>
    /// <param name="pdfPath">Absolute path the PDF is written to.</param>
    /// <param name="timeout">How long the attempt is given (§2.2 rule 1: 300 s).</param>
    /// <returns>What happened.</returns>
    public ExportAttempt Export(string workbookPath, string pdfPath, TimeSpan timeout);

    /// <summary>
    /// Kills the Excel this rig drives and starts a fresh one — FS-13 §2.2 rule 1's response to a
    /// timeout. A hung Excel does not answer COM, so nothing gentler is available.
    /// </summary>
    /// <returns>Null when a new instance is up; otherwise why there is not one.</returns>
    public string? Restart();
}
