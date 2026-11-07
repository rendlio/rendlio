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
/// <para>
/// <b>The environment rows are checked here too, and they have to be.</b> The FS-12 §16 deny-list
/// carries <c>RENDLIO_FONTS_DIR</c> and <c>RENDLIO_RECALCULATE</c> beside the flags, and
/// <see cref="SandboxPolicy"/>'s own remarks say why: "a host can reach a font directory without
/// passing an option — <c>RENDLIO_FONTS_DIR</c> is read from the environment (FS-06 §1 step 1) —
/// and §12.4 admits no route to a non-bundled font under the sandbox". Until FS-10 §7's precedence
/// landed, those two rows were unreachable and a check for them would have been asserting a refusal
/// for a value nothing read; now that the variables reach
/// <see cref="ConvertOptionsReader.TryReadEnvironment"/> they are a live route into the capability
/// §16 takes away, so they are refused on the same terms as their flags. A host that set the
/// variable <em>and</em> passed the flag is told about both: they are two deny-list rows, and
/// fixing one leaves the other.
/// </para>
/// <para>
/// The environment is read before argv, which is <see cref="ConvertOptionsReader"/>'s order and for
/// its reason — §7 is the run's environment where §2 is its invocation.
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
    /// The environment variables FS-12 §16's deny-list names, in FS-10 §7's order.
    /// </summary>
    /// <remarks>
    /// Named here rather than filtered out of <see cref="SandboxPolicy.DenyList"/>, because a row
    /// of that table is a string and nothing about it says whether it is a flag or a variable —
    /// and a rule that took every row without a leading dash would silently start reading a name
    /// FS-10 §7 does not give this binary the moment §16 gained one.
    /// <c>Rendlio.Cli.Tests</c> holds this list against the deny-list from the side that can see
    /// both, so a §16 row added for a variable fails a test rather than going unchecked.
    /// </remarks>
    internal static IReadOnlyList<string> DeniedVariables { get; } =
    [
        CliEnvironment.FontsDirVariable,
        CliEnvironment.RecalculateVariable,
    ];

    /// <summary>
    /// Every FS-12 §16 refusal a run earns: the environment first, then the options as typed.
    /// </summary>
    /// <param name="sandbox">The run's policy. Outside the sandbox nothing is refused.</param>
    /// <param name="commandLine">The parse, whose option rows carry their FS-10 §2 spellings.</param>
    /// <param name="host">What the run reads from outside its arguments.</param>
    /// <returns>The W8112 messages, one per refused option row; empty when none is refused.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static IReadOnlyList<string> For(
        SandboxPolicy sandbox,
        ParsedCommandLine commandLine,
        CliHost host)
    {
        ArgumentNullException.ThrowIfNull(sandbox);
        ArgumentNullException.ThrowIfNull(commandLine);
        ArgumentNullException.ThrowIfNull(host);

        List<string> refused = [];
        HashSet<string> reported = new(StringComparer.Ordinal);

        foreach (string variable in DeniedVariables)
        {
            // An unset — or, per FS-12 §5's carve-out, an empty — variable has asked for nothing,
            // so there is nothing to refuse. The value is passed on because one of the two rows is
            // value-scoped: RENDLIO_RECALCULATE=off is the mode this build runs in anyway and §16.3
            // denies only strict-v1.
            if (CliEnvironment.Value(host, variable) is string value
                && sandbox.Validate(variable, value) is { } denied
                && reported.Add(variable))
            {
                refused.Add(denied.Format(SecurityWarnings.Messages));
            }
        }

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
