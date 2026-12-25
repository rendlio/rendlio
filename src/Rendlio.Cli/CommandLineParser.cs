using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Cli;

/// <summary>
/// One option as the command line carried it: the row it named, and the value that followed when
/// the row takes one.
/// </summary>
/// <param name="Option">The FS-10 §2 row.</param>
/// <param name="Value">The next token, or <see langword="null"/> for a flag.</param>
public sealed record ParsedOption(CliOption Option, string? Value);

/// <summary>
/// A command line that matched the grammar: the positional arguments and every option occurrence,
/// in the order they were typed.
/// </summary>
/// <param name="Arguments">Positional arguments — for <c>convert</c>, the input.</param>
/// <param name="Options">
/// Every occurrence, <b>not</b> collapsed to one per row. FS-10 §2 marks one option repeatable
/// (<c>--fonts-dir</c>) and states no rule for any other row passed twice, so this type records what
/// was typed and leaves the reading to whichever option's semantics are at stake — FS-10 OPEN-5.
/// Collapsing here would be that rule, chosen silently and applied to every row at once.
/// </param>
public sealed record ParsedCommandLine(
    IReadOnlyList<string> Arguments,
    IReadOnlyList<ParsedOption> Options)
{
    /// <summary>The value of the last occurrence of an option, or <see langword="null"/>.</summary>
    /// <param name="name">The option's long name.</param>
    /// <returns>The value, or null when the option was not passed or is a flag.</returns>
    /// <remarks>
    /// "Last" is this accessor's convenience and not a ruling on FS-10 OPEN-5: a caller that needs
    /// to know a row was passed twice reads <see cref="Options"/>, which keeps both.
    /// </remarks>
    public string? ValueOf(string name) => Options
        .Where(option => string.Equals(option.Option.Name, name, StringComparison.Ordinal))
        .Select(static option => option.Value)
        .LastOrDefault();

    /// <summary>Whether an option was passed at all.</summary>
    /// <param name="name">The option's long name.</param>
    /// <returns>Whether it occurs.</returns>
    public bool Has(string name) =>
        Options.Any(option => string.Equals(option.Option.Name, name, StringComparison.Ordinal));
}

/// <summary>
/// Why a command line was refused. FS-10 §1 sends it to stderr; FS-10 §4 gives it exit 3 and
/// requires the message to say exactly what is wrong and what to do about it.
/// </summary>
/// <param name="Message">
/// One line, ASCII, without the program name — <c>RendlioCli</c> prefixes that.
/// </param>
/// <param name="OptionsFor">
/// The command whose option table the usage block should list as well as the commands, or
/// <see langword="null"/> for none. Set for a failure inside a command, where the remedy is a flag
/// the user has not seen; null for a top-level or verb-level failure, where a table would bury the
/// one line that matters.
/// </param>
/// <param name="Remedy">
/// What to do about it, for a failure that is not in what the user typed: an environment variable, or
/// a file. Printed in place of the usage block, which has nothing to say about either (FS-10 §4).
/// </param>
public sealed record UsageError(string Message, string? OptionsFor = null, string? Remedy = null);

/// <summary>
/// Reads argv against an FS-10 §2 option table. Arity and option identity only: this is where
/// "unknown option" and "option requires a value" are decided, and it is deliberately <b>not</b>
/// where a value is validated.
/// </summary>
/// <remarks>
/// The split matters, because the two halves belong to different parts of FS-10. That <c>--dpi</c>
/// exists, takes one value and is spelled with two dashes is §2's option table, which
/// <see cref="CliGrammar.ConvertOptionTable"/> mirrors. That the value must be 96–600 and that 700
/// is exit 3 with no silent clamping is §2's semantics for that row, and belongs with the code that
/// applies it — a parser that validated as well would have to know every row's meaning, and every
/// later flag would edit this file.
/// </remarks>
public static class CommandLineParser
{
    /// <summary>
    /// Parses the tokens after a command name.
    /// </summary>
    /// <param name="command">
    /// The command being parsed, so a usage error can name the table whose rows are its remedy.
    /// </param>
    /// <param name="table">The command's FS-10 §2 or §3 option rows.</param>
    /// <param name="tokens">The tokens after the command name, in order.</param>
    /// <param name="commandLine">The parse, when the tokens matched the grammar.</param>
    /// <param name="error">The usage error, when they did not.</param>
    /// <returns>Whether the tokens matched the grammar.</returns>
    /// <exception cref="ArgumentNullException">Any of the first three arguments is null.</exception>
    public static bool TryParse(
        string command,
        IReadOnlyList<CliOption> table,
        IReadOnlyList<string> tokens,
        [NotNullWhen(true)] out ParsedCommandLine? commandLine,
        [NotNullWhen(false)] out UsageError? error)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(tokens);

        List<string> arguments = [];
        List<ParsedOption> options = [];

        for (int index = 0; index < tokens.Count; index++)
        {
            string token = tokens[index];

            if (table.FirstOrDefault(option => option.Matches(token)) is CliOption row)
            {
                if (row.Value == OptionValue.None)
                {
                    options.Add(new ParsedOption(row, null));
                    continue;
                }

                if (index + 1 >= tokens.Count)
                {
                    commandLine = null;
                    error = new UsageError(
                        $"option '{token}' requires a value: {row.Syntax}",
                        command);
                    return false;
                }

                options.Add(new ParsedOption(row, tokens[++index]));
                continue;
            }

            // FS-10 §1's one-token form, `--format=pdf`. Long names only, and split at the first `=`,
            // so a value may carry its own.
            if (token.StartsWith("--", StringComparison.Ordinal)
                && token.IndexOf('=', StringComparison.Ordinal) is > 0 and int equals
                && table.FirstOrDefault(option => option.Matches(token[..equals])) is CliOption joined)
            {
                if (joined.Value == OptionValue.None)
                {
                    commandLine = null;
                    error = new UsageError($"option '{joined.Name}' takes no value", command);
                    return false;
                }

                options.Add(new ParsedOption(joined, token[(equals + 1)..]));
                continue;
            }

            // A bare '-' is FS-10 §2's stream token on either side of a conversion, so it is an
            // argument and not a malformed option. Everything else starting with a dash claims to
            // be an option, and the table is the whole of what this build accepts.
            if (string.Equals(token, CliGrammar.StreamToken, StringComparison.Ordinal)
                || !token.StartsWith('-'))
            {
                arguments.Add(token);
                continue;
            }

            commandLine = null;
            error = UnknownOption(command, table, token);
            return false;
        }

        commandLine = new ParsedCommandLine(arguments, options);
        error = null;
        return true;
    }

    /// <summary>
    /// Whether <c>--help</c> or <c>-h</c> stands among a command's tokens as itself, and not as the
    /// value of the option before it: <c>--title -h</c> names a document and asks for nothing.
    /// </summary>
    /// <param name="table">The command's option rows.</param>
    /// <param name="tokens">The tokens after the command name.</param>
    /// <returns>Whether the command line asks for help.</returns>
    /// <exception cref="ArgumentNullException">Either argument is null.</exception>
    public static bool AsksForHelp(IReadOnlyList<CliOption> table, IReadOnlyList<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(tokens);

        for (int index = 0; index < tokens.Count; index++)
        {
            string token = tokens[index];
            if (CliGrammar.IsHelp(token))
            {
                return true;
            }

            if (table.FirstOrDefault(option => option.Matches(token)) is { Value: not OptionValue.None })
            {
                index++;
            }
        }

        return false;
    }

    /// <summary>
    /// The message for a token that named no row — with the remedy FS-10 §4 asks for when the token
    /// is a real option written in a form the grammar does not accept.
    /// </summary>
    private static UsageError UnknownOption(string command, IReadOnlyList<CliOption> table, string token)
    {
        // `-o=out.pdf` is the near miss worth naming: a short name takes its value as the next
        // argument, and "unknown option '-o=out.pdf'" tells a user nothing they can act on.
        int equals = token.IndexOf('=', StringComparison.Ordinal);
        if (equals > 0
            && table.FirstOrDefault(option => option.Matches(token[..equals])) is CliOption row)
        {
            return new UsageError(
                $"option '{row.Name}' takes its value as the next argument: {row.Syntax}",
                command);
        }

        return new UsageError($"unknown option '{token}'", command);
    }
}
