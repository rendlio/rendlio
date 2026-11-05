using Rendlio.Licensing;
using Rendlio.Report;

namespace Rendlio.Cli;

/// <summary>
/// <c>rendlio sheets license info</c> and <c>rendlio sheets license validate &lt;file&gt;</c> —
/// FS-10 §3's two informational verbs, rendering FS-15 §10's block.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Two verbs, one difference, and it is the exit code.</strong> Both run FS-15 §4's
/// discovery and §5's verification and print the same §10 block, because a user who has just been
/// told "invalid" needs to know <em>which</em> licence was invalid and why. What differs is what the
/// process returns: <c>info</c> is "informational (FS-10 §3)" and exits <b>0 always</b>, so
/// <c>rendlio sheets license info</c> in a script never stops it; <c>validate</c> is "the scriptable
/// check" and exits <b>0 valid / 3 invalid</b> (§10). Printing on both is not a choice: FS-10 §4's
/// exit-3 row requires the message to say "exactly what and the remedy", and a silent 3 would
/// satisfy nothing.
/// </para>
/// <para>
/// <strong>Which outcomes <c>validate</c> calls invalid.</strong> FS-15 §5 step 9 concludes in three
/// ways and exactly one of them is <c>Invalid</c>, so that is the 3 — and because <c>validate</c>
/// names its file, the source is explicit (§4 item 1) and every verification failure lands there.
/// The two <see cref="LicenseOutcomeKind.Evaluation"/> outcomes a named file can reach are §5 step
/// 8's time rules, and step 8a says of its own in so many words that it is
/// "verified-but-out-of-maintenance … (NOT invalid)". So an out-of-maintenance licence and an
/// expired trial exit 0 with a <c>Status: EVALUATION</c> block that says why — which is the honest
/// answer to "is this file a valid licence": it is, and it will not stop this build being
/// watermarked.
/// </para>
/// <para>
/// <strong>Neither verb converts, and neither is gated on anything that does.</strong> That is why
/// they land while <c>convert</c> is still refused for want of a layout and an output stage: FS-15
/// §10's block is a function of the licence, the embedded keys and this build's stamp, and none of
/// the three needs a workbook.
/// </para>
/// </remarks>
internal static class LicenseCommand
{
    /// <summary>
    /// Runs <c>license</c> against the tokens after the verb.
    /// </summary>
    /// <param name="diagnostics">Where every human line goes (FS-10 §1: stderr).</param>
    /// <param name="rest">The tokens after <c>license</c>.</param>
    /// <param name="host">The run's FS-15 §4 discovery inputs.</param>
    /// <returns>The process exit code, from the FS-09 §4 ladder.</returns>
    internal static int Run(TextWriter diagnostics, IReadOnlyList<string> rest, CliHost host)
    {
        if (!CommandLineParser.TryParse(
                CliGrammar.License,
                CliGrammar.LicenseOptionTable,
                rest,
                out ParsedCommandLine? commandLine,
                out UsageError? error))
        {
            return CliDiagnostics.Refuse(diagnostics, error);
        }

        if (commandLine.Arguments.Count == 0)
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"'{CliGrammar.ProductSegment} {CliGrammar.License}' needs a subcommand: "
                + $"'{CliGrammar.InfoSubcommand}' to show the licence in force, or "
                + $"'{CliGrammar.ValidateSubcommand} <file>' to check one"));
        }

        string subcommand = commandLine.Arguments[0];
        IReadOnlyList<string> arguments = [.. commandLine.Arguments.Skip(1)];

        return subcommand switch
        {
            CliGrammar.InfoSubcommand => Info(diagnostics, arguments, host),
            CliGrammar.ValidateSubcommand => Validate(diagnostics, arguments, host),
            _ => CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"unknown subcommand '{subcommand}'; "
                + $"'{CliGrammar.ProductSegment} {CliGrammar.License}' takes "
                + $"'{CliGrammar.InfoSubcommand}' or "
                + $"'{CliGrammar.ValidateSubcommand} <file>'")),
        };
    }

    /// <summary>
    /// FS-10 §3's <c>license info</c>: the licence in force, and exit 0 whatever it is.
    /// </summary>
    /// <param name="diagnostics">Where the block goes.</param>
    /// <param name="arguments">The tokens after <c>info</c>, which must be none.</param>
    /// <param name="host">The run's discovery inputs.</param>
    /// <returns>Exit 0, unless the command line itself was wrong.</returns>
    /// <remarks>
    /// <b>Exit 0 even for an invalid explicit licence.</b> §10 writes "Exit code: <b>0 always</b> —
    /// the command is informational", with no exception, and FS-15 §12's exit 3 is stated for a
    /// <em>conversion</em> under an invalid explicit licence. A command that reported the licence
    /// and refused would be <c>validate</c>, which is the verb §10 points a script at.
    /// </remarks>
    private static int Info(TextWriter diagnostics, IReadOnlyList<string> arguments, CliHost host)
    {
        if (arguments.Count > 0)
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"unexpected argument '{arguments[0]}'; "
                + $"'{CliGrammar.License} {CliGrammar.InfoSubcommand}' takes none — did you mean "
                + $"'{CliGrammar.License} {CliGrammar.ValidateSubcommand} {arguments[0]}'?"));
        }

        Write(diagnostics, LicenseGate.Resolve(host, explicitPath: null));
        return ReportStatus.Success.ToExitCode();
    }

    /// <summary>
    /// FS-10 §3's <c>license validate &lt;file&gt;</c>: exit 0 valid / 3 invalid.
    /// </summary>
    /// <param name="diagnostics">Where the block goes.</param>
    /// <param name="arguments">The tokens after <c>validate</c> — exactly one, the file.</param>
    /// <param name="host">The run's discovery inputs.</param>
    /// <returns>Exit 0 or 3.</returns>
    /// <remarks>
    /// The argument is always a path, and FS-10 §5's <c>community</c> token is deliberately not
    /// accepted here: §3 writes the argument as <c>&lt;file&gt;</c>, and the token asserts a tier
    /// for a <em>run</em> rather than naming a licence to check. A file called <c>community</c>
    /// therefore validates as the file it is.
    /// </remarks>
    private static int Validate(TextWriter diagnostics, IReadOnlyList<string> arguments, CliHost host)
    {
        if (arguments.Count == 0)
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"'{CliGrammar.License} {CliGrammar.ValidateSubcommand}' needs the licence file to "
                + "check"));
        }

        if (arguments.Count > 1)
        {
            return CliDiagnostics.Refuse(diagnostics, new UsageError(
                $"unexpected argument '{arguments[1]}'; "
                + $"'{CliGrammar.License} {CliGrammar.ValidateSubcommand}' checks one file"));
        }

        LicenseOutcome outcome = LicenseGate.Resolve(host, arguments[0]);
        Write(diagnostics, outcome);

        if (outcome.Kind != LicenseOutcomeKind.Invalid)
        {
            return ReportStatus.Success.ToExitCode();
        }

        // FS-10 §4's exit-3 row asks for the remedy as well as the diagnosis, and the diagnosis is
        // the block's own Status: line and the §14 message under it.
        diagnostics.WriteLine("  " + LicenseGate.Remedy.ForValidate(outcome.Reason));
        return ReportStatus.InvalidInput.ToExitCode();
    }

    /// <summary>Writes FS-15 §10's block.</summary>
    /// <param name="diagnostics">Where it goes — stderr, per FS-10 §1.</param>
    /// <param name="outcome">What FS-15 §5 concluded.</param>
    private static void Write(TextWriter diagnostics, LicenseOutcome outcome)
    {
        foreach (string line in LicenseInfoBlock.Lines(outcome))
        {
            diagnostics.WriteLine(line);
        }
    }
}
