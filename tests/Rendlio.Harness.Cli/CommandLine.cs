namespace Rendlio.Harness.Cli;

/// <summary>One parsed command line.</summary>
/// <param name="Verb">The FS-13 §7 verb.</param>
/// <param name="Values">
/// The values given for each of the verb's own options, keyed by option name including its dashes.
/// A flag that was given maps to an empty list; an option that was not given is absent.
/// </param>
/// <param name="CorpusOverride"><c>--corpus</c>, or null to take <c>paths.corpus</c> from the config.</param>
/// <param name="RepoRootOverride"><c>--repo-root</c>, or null to walk up for <c>rendlio.sln</c>.</param>
internal sealed record Invocation(
    Verb Verb,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Values,
    string? CorpusOverride,
    string? RepoRootOverride)
{
    /// <summary>The single value of an option, or null when it was not given.</summary>
    /// <param name="option">The option name including its dashes.</param>
    /// <returns>The value, or null.</returns>
    internal string? Value(string option) =>
        Values.TryGetValue(option, out IReadOnlyList<string>? values) && values.Count > 0 ? values[0] : null;

    /// <summary>Whether a flag was given.</summary>
    /// <param name="option">The option name including its dashes.</param>
    /// <returns><see langword="true"/> when present.</returns>
    internal bool Given(string option) => Values.ContainsKey(option);
}

/// <summary>
/// Parses <c>harness &lt;verb&gt; [options]</c> against <see cref="Verbs.All"/>.
/// </summary>
/// <remarks>
/// The grammar is data, so this parser has no per-verb branches and cannot drift from the table it
/// reads. A usage error is a message and never an exception: FS-13 §4.2 gives the harness three exit
/// codes, and a stack trace under any of them tells an operator nothing about the command they typed.
/// </remarks>
internal static class CommandLine
{
    /// <summary>The outcome of one parse: an invocation, or the reason there is not one.</summary>
    /// <param name="Invocation">The parsed command line, or null.</param>
    /// <param name="UsageError">One line naming what is wrong, or null on success.</param>
    internal sealed record Result(Invocation? Invocation, string? UsageError);

    /// <summary>Parses a command line.</summary>
    /// <param name="args">The arguments, verb first.</param>
    /// <returns>The invocation, or the usage error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
    internal static Result Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length == 0)
        {
            return Failed("no verb given");
        }

        Verb? verb = Verbs.Find(args[0]);
        if (verb is null)
        {
            return Failed(
                "unknown verb '" + args[0] + "' — FS-13 §7 defines "
                    + string.Join(", ", Verbs.All.Select(candidate => candidate.Name)));
        }

        var values = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        string? corpus = null;
        string? repoRoot = null;

        for (int index = 1; index < args.Length; index++)
        {
            string option = args[index];

            if (string.Equals(option, Verbs.CorpusOption, StringComparison.Ordinal)
                || string.Equals(option, Verbs.RepoRootOption, StringComparison.Ordinal))
            {
                if (!TrySingle(args, ref index, option, out string? value, out string? error))
                {
                    return Failed(error!);
                }

                if (string.Equals(option, Verbs.CorpusOption, StringComparison.Ordinal))
                {
                    if (corpus is not null)
                    {
                        return Failed(option + " was given twice");
                    }

                    corpus = value;
                }
                else
                {
                    if (repoRoot is not null)
                    {
                        return Failed(option + " was given twice");
                    }

                    repoRoot = value;
                }

                continue;
            }

            VerbOption? declared = verb.Options
                .FirstOrDefault(candidate => string.Equals(candidate.Name, option, StringComparison.Ordinal));
            if (declared is null)
            {
                return Failed(
                    "'" + verb.Name + "' takes no option '" + option + "' — " + verb.Usage);
            }

            if (values.ContainsKey(option))
            {
                return Failed(option + " was given twice");
            }

            switch (declared.Arity)
            {
                case OptionArity.Flag:
                    values[option] = [];
                    break;

                case OptionArity.Single:
                    if (!TrySingle(args, ref index, option, out string? single, out string? singleError))
                    {
                        return Failed(singleError!);
                    }

                    values[option] = [single!];
                    break;

                case OptionArity.List:
                default:
                    var list = new List<string>();
                    while (index + 1 < args.Length && !IsOption(args[index + 1]))
                    {
                        list.Add(args[++index]);
                    }

                    if (list.Count == 0)
                    {
                        return Failed(option + " requires at least one value");
                    }

                    values[option] = list;
                    break;
            }
        }

        string[] missing =
        [
            .. verb.Options
                .Where(option => option.Required && !values.ContainsKey(option.Name))
                .Select(option => option.Name),
        ];

        if (missing.Length > 0)
        {
            return Failed("'" + verb.Name + "' requires " + string.Join(" and ", missing) + " — " + verb.Usage);
        }

        // FS-13 §7's `(a | b)` clause. Both arms are ordinary options above, so a line naming one is
        // already parsed; what is checked here is the count, and both directions are usage errors
        // for the same reason. `harness run` with neither has not said which of §4's two gates it
        // is, and `harness run --nightly --smoke` has asked for a full-corpus run under a ten-minute
        // budget, which is neither of them.
        string[] given =
        [
            .. verb.ExactlyOneOf.Where(values.ContainsKey),
        ];

        if (verb.ExactlyOneOf.Count > 0 && given.Length != 1)
        {
            return Failed(
                "'" + verb.Name + "' takes exactly one of "
                    + string.Join(" or ", verb.ExactlyOneOf)
                    + (given.Length == 0 ? " and was given neither" : " and was given both")
                    + " — " + verb.Usage);
        }

        return new Result(new Invocation(verb, values, corpus, repoRoot), null);
    }

    private static bool TrySingle(
        string[] args,
        ref int index,
        string option,
        out string? value,
        out string? error)
    {
        if (index + 1 >= args.Length)
        {
            value = null;
            error = option + " requires a value";
            return false;
        }

        string candidate = args[index + 1];
        if (IsOption(candidate))
        {
            // Catches `--profile --ids a b`, which would otherwise silently score a profile called
            // "--ids".
            value = null;
            error = option + " requires a value, but the next argument is '" + candidate + "'";
            return false;
        }

        if (string.IsNullOrWhiteSpace(candidate))
        {
            // A usage error rather than an empty path reaching Path.GetFullPath, where it becomes an
            // exception under exit code 2 and reads as "the harness broke".
            value = null;
            error = option + " was given an empty value";
            return false;
        }

        index++;
        value = candidate;
        error = null;
        return true;
    }

    private static bool IsOption(string argument) => argument.StartsWith("--", StringComparison.Ordinal);

    private static Result Failed(string usageError) => new(null, "usage: " + usageError);
}
