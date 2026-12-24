namespace Rendlio.Cli;

/// <summary>
/// The usage block FS-10 §1 sends to stderr when a command line does not match the grammar, and
/// FS-10 §4 pairs with exit 3 and the requirement that the message say "exactly what and the
/// remedy".
/// </summary>
/// <remarks>
/// <para>
/// Rendered from <see cref="CliGrammar"/> rather than written out, so the block cannot document a
/// command or a flag the binary does not accept — which is the failure mode of every hand-maintained
/// usage text, and the reason FS-10 §8 makes <c>cli-spec.json</c> the single source for the docs
/// site.
/// </para>
/// <para>
/// <b>ASCII only.</b> A published apphost writes redirected stderr in the console's OEM code page on
/// Windows and UTF-8 on Linux (<c>docs/DEVELOPMENT.md</c> §6 row 5), so a non-ASCII character in
/// this block reads correctly on one platform and as mojibake on the other — and it is read at
/// exactly the moment a user is already confused. FS-10 §6's Unicode summary is the deliberate
/// exception, and it carries a stated ASCII fallback.
/// </para>
/// </remarks>
public static class Usage
{
    /// <summary>Where a usage block sends a reader.</summary>
    public const string DocsLink = "rendlio.com/docs";

    /// <summary>Where FS-10 §4's exit-5 message sends one.</summary>
    public const string IssuesLink = "https://github.com/rendlio/rendlio/issues";

    /// <summary>The number of columns the command and option lists align their help text at.</summary>
    private const int HelpColumn = 42;

    /// <summary>Writes the usage block.</summary>
    /// <param name="diagnostics">Where human text goes — stderr, per FS-10 §1.</param>
    /// <param name="optionsFor">
    /// The command whose option table to list as well, or <see langword="null"/> for none. Set
    /// when the failure was inside a command, where the remedy is a flag the user has not seen;
    /// null for a top-level or verb-level failure, where twenty option rows would bury the one
    /// line that matters.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> is null.</exception>
    public static void Write(TextWriter diagnostics, string? optionsFor = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);

        diagnostics.WriteLine(
            $"usage: {CliGrammar.Binary} {CliGrammar.ProductSegment} <command> [arguments] [options]");
        diagnostics.WriteLine($"       {CliGrammar.Binary} {CliGrammar.VersionFlag}");
        diagnostics.WriteLine(
            $"       {CliGrammar.Binary} {CliGrammar.ProductSegment} <command> {CliGrammar.HelpFlag}");
        diagnostics.WriteLine();
        diagnostics.WriteLine("commands:");
        foreach (CliCommand command in CliGrammar.CommandTable)
        {
            WriteRow(diagnostics, command.Syntax, command.Help);
        }

        if (optionsFor is not null && CliGrammar.OptionTableFor(optionsFor) is { Count: > 0 } options)
        {
            diagnostics.WriteLine();
            diagnostics.WriteLine($"{optionsFor} options:");
            foreach (CliOption option in options)
            {
                WriteRow(diagnostics, option.Syntax, Describe(option));
            }
        }

        diagnostics.WriteLine();
        diagnostics.WriteLine($"docs: {DocsLink}");
    }

    /// <summary>The option's help, with its default appended when it has one.</summary>
    private static string Describe(CliOption option) =>
        option.Default is null ? option.Help : $"{option.Help} (default {option.Default})";

    /// <summary>
    /// One aligned row. Padded rather than tab-separated: a tab renders at a width the terminal
    /// chooses, so the block would be ragged on the console it is being read on.
    /// </summary>
    private static void WriteRow(TextWriter diagnostics, string syntax, string help)
    {
        // A syntax fragment longer than the help column gets one space rather than a negative pad;
        // the row wraps, which is better than an exception thrown while reporting a usage error.
        int padding = Math.Max(1, HelpColumn - syntax.Length);
        diagnostics.WriteLine($"  {syntax}{new string(' ', padding)}{help}");
    }
}
