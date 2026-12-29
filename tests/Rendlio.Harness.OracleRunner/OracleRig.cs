using Rendlio.Harness.Cli;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.OracleRunner;

/// <summary>What one export attempt did.</summary>
internal enum ExportOutcome
{
    /// <summary>Excel wrote the PDF.</summary>
    Exported,

    /// <summary>The attempt ran past its timeout — FS-13 §2.2 rule 1's retry trigger.</summary>
    TimedOut,

    /// <summary>
    /// Excel declined the workbook, or found nothing in it to print. Not retried: §2.2 rule 1 retries a
    /// hang, not a refusal.
    /// </summary>
    Failed,

    /// <summary>
    /// There is no PDF and Excel has not declined the workbook: the file could not be written, or a call
    /// that is not about the workbook failed. Not retried, and not remembered against the workbook.
    /// </summary>
    NoAnswer,

    /// <summary>
    /// The Excel behind the call is gone — <see cref="RigLoss"/>'s HRESULTs. Retried, because this
    /// is not an answer about the workbook.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="Failed"/> and not a shade of it. A refusal is Excel reading the
    /// bytes and declining them, which FS-13 §1.8 counts; a lost rig said nothing about any file,
    /// and counting it as a refusal is what turned one Excel death into 607 published refusals
    /// (RE-1278). Separate from <see cref="TimedOut"/> too, although both are answered by a
    /// restart: a hang leaves an Excel holding the workbook that has to be killed, and a death has
    /// already released it.
    /// </remarks>
    RigLost,
}

/// <summary>One attempt at exporting one workbook.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Detail">
/// The COM failure on one line, or how long the attempt was given; of an export, what a person has to know
/// about its pages, and usually nothing. This is the <c>{comError}</c> of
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
/// <param name="Machine">The machine, as <see cref="WindowsMachineState.Read"/> read it.</param>
/// <remarks>
/// <para>Once per run because these are properties of the machine, and a rig whose fonts or theme
/// changed mid-run has invalidated the run rather than produced two kinds of baseline. §2.1's run
/// profile forbids anyone touching the machine while a run executes; this record is the shape of
/// that assumption.</para>
/// <para><strong>It does not carry the Excel build.</strong> An earlier revision did, and nothing
/// read it: the build a sidecar records is the pinned one (<see cref="ExportRun"/> takes it from the
/// baseline), and <see cref="ExcelOracleRig.Start"/> refuses to hand back a rig whose own reading
/// disagrees with that pin. A second copy of the build here would be a field a later reader could
/// mistake for the authority, differing from it only in the case that has already been refused.</para>
/// </remarks>
internal sealed record RigState(RigMachineState Machine)
{
    /// <summary>The rig, as <c>docs/ops/oracle-rig.md</c> §1 registers it.</summary>
    internal string MachineName => Machine.Machine;

    /// <summary>FS-13 §2.5's font-list hash — <c>tools/font-profiles</c>' form.</summary>
    internal string FontListHash => Machine.FontListHash;

    /// <summary>FS-13 §2.1's hash of the live system colours.</summary>
    internal string ResolvedPaletteHash => Machine.ResolvedPaletteHash;

    /// <summary>FS-13 §2.1's regional registration — the machine's user locale.</summary>
    internal OracleRegionalSettings Regional => Machine.Regional;
}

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
    /// <param name="conditions">What Excel is told about this workbook first (§2.2 rules 4 and 5).</param>
    /// <param name="timeout">How long the attempt is given (§2.2 rule 1: 300 s).</param>
    /// <returns>What happened.</returns>
    public ExportAttempt Export(string workbookPath, string pdfPath, ExportConditions conditions, TimeSpan timeout);

    /// <summary>
    /// The per-sheet page counts Excel reported for the workbook the last <see cref="Export"/> call
    /// exported — FS-13 §2.2 rule 3's <c>sheetPages</c>.
    /// </summary>
    /// <value>One row per worksheet in <c>Worksheets</c> order, or null when none was read.</value>
    /// <remarks>
    /// <para><strong>A property of the last export, not an argument of it.</strong> The counts are
    /// read inside the same apartment call that opens the workbook and before it is closed — a
    /// second call could not reach them, because <c>PageSetup.Pages.Count</c> needs the workbook
    /// open and a printer context, and re-opening the file would be a second reading of a second
    /// state. <see cref="Export"/> returns an outcome rather than a payload because §2.2 rule 1's
    /// retry loop is written against that outcome, and threading a nullable payload through it
    /// would put the sidecar's business inside the retry state machine.</para>
    /// <para><strong>Null is a reading that did not happen</strong> — an export that failed, or a
    /// rig that cannot answer — and an empty list is a workbook with no worksheet. The sidecar
    /// writes the member only for the first, so a v1 and a lost reading are never confused.</para>
    /// </remarks>
    public IReadOnlyList<OracleSheetPages>? LastSheetPages { get; }

    /// <summary>
    /// Kills the Excel this rig drives and starts a fresh one — FS-13 §2.2 rule 1's response to a
    /// timeout, and §2.2's amendment of 2026-12-09 for an instance that died. A hung Excel does not
    /// answer COM, so nothing gentler is available, and a dead one has nothing left to ask.
    /// </summary>
    /// <returns>Null when a new instance is up; otherwise why there is not one.</returns>
    public string? Restart();
}
