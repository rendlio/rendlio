using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// How this binary surfaces an FS-12 §16 refusal: the W8112 entries a command line earns under
/// <c>RENDLIO_SANDBOX=1</c>, and the lines they print.
/// </summary>
/// <remarks>
/// <para>
/// <b>The CLI decides nothing here.</b> Sandbox mode is engine-level — the flag, the deny-list and
/// the W8112 <c>GuardFault</c> are all <see cref="SandboxPolicy"/>'s, so that a host embedding
/// Rendlio in an untrusted-upload path gets the same protection without a command line. This type
/// is the surfacing half only: which of a command line's options to hand the policy, and what a
/// refusal reads like on stderr.
/// </para>
/// <para>
/// <b>One line per refused option, and every occurrence is checked.</b> §16 refuses each option on
/// its own, so a command line carrying two denied options is told about both rather than about
/// whichever was read first. The dedup is by option <em>row</em> and not by occurrence: a repeated
/// <c>--fonts-dir</c> is one option asked for twice, and two identical lines would be noise. Every
/// occurrence is still passed to the policy, because one row of the deny-list is value-scoped —
/// <c>--recalculate</c> is denied at <c>strict-v1</c> and allowed at <c>off</c> — and a check that
/// read only the last occurrence would let <c>--recalculate strict-v1 --recalculate off</c> through
/// a security boundary on an argument order. FS-10 OPEN-5 has not settled what a repeated row
/// means, and this is the branch that is fail-closed under every candidate ruling.
/// </para>
/// </remarks>
internal static class SandboxRefusal
{
    /// <summary>
    /// The remedy FS-10 §4 asks for beside the W8112 message.
    /// </summary>
    /// <remarks>
    /// Deliberately generic. W8112's own message names the option, and the deny-list is a table
    /// that grows (§16.4), so a remedy restating which capabilities the sandbox takes away would
    /// be a second copy of §16 going stale in a stderr string. ASCII, for the reason
    /// <see cref="CliOption.Help"/> gives.
    /// </remarks>
    internal const string Remedy =
        "Sandbox mode (" + ResourceLimitRegistry.SandboxVariable + "=1) refuses this option. Drop "
        + "it from the command line, or run outside sandbox mode.";

    /// <summary>
    /// Every FS-12 §16 refusal a parsed command line earns, in the order the options were typed.
    /// </summary>
    /// <param name="sandbox">The run's policy. Outside the sandbox nothing is refused.</param>
    /// <param name="commandLine">The parse, whose option rows carry their FS-10 §2 spellings.</param>
    /// <returns>The W8112 messages, one per refused option row; empty when none is refused.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    internal static IReadOnlyList<string> For(SandboxPolicy sandbox, ParsedCommandLine commandLine)
    {
        ArgumentNullException.ThrowIfNull(sandbox);
        ArgumentNullException.ThrowIfNull(commandLine);

        List<string> refused = [];
        HashSet<string> reported = new(StringComparer.Ordinal);

        foreach (ParsedOption occurrence in commandLine.Options)
        {
            // The option's canonical name and never the token as typed: the deny-list is spelled in
            // FS-12 §16's long-name form, and `-o` would miss a row that named `--output`.
            if (sandbox.Validate(occurrence.Option.Name, occurrence.Value) is not { } fault
                || !reported.Add(occurrence.Option.Name))
            {
                continue;
            }

            refused.Add(fault.Format(SecurityWarnings.Messages));
        }

        return refused;
    }

    /// <summary>
    /// Writes the refusals and returns FS-12 §16's exit code.
    /// </summary>
    /// <param name="diagnostics">Where every human line goes (FS-10 §1: stderr).</param>
    /// <param name="refusals">The messages from <see cref="For"/>; must not be empty.</param>
    /// <returns>Exit 3, from FS-09 §4's ladder.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="refusals"/> is empty. Guarded rather than merely documented: with no message
    /// above it the remedy line below would be the whole of what a user is told, and the run would
    /// still end at exit 3 — a refusal that names nothing, which is the shape FS-10 §4's "message
    /// says exactly what and the remedy" exists to rule out. Both call sites test
    /// <c>{ Count: &gt; 0 }</c> first, so this is unreachable and is a contract, not a branch.
    /// </exception>
    /// <remarks>
    /// The usage block is deliberately not printed. Nothing the user typed is misspelled — the
    /// option exists, takes the value it was given, and is refused by the mode the process is
    /// running in — so twenty option rows would bury the one line that matters.
    /// </remarks>
    internal static int Refuse(TextWriter diagnostics, IReadOnlyList<string> refusals)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(refusals);
        ArgumentOutOfRangeException.ThrowIfZero(refusals.Count);

        foreach (string refusal in refusals)
        {
            diagnostics.WriteLine($"{CliGrammar.Binary}: {refusal}");
        }

        diagnostics.WriteLine("  " + Remedy);
        return ReportStatus.InvalidInput.ToExitCode();
    }
}
