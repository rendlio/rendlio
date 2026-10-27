using System.Diagnostics.CodeAnalysis;

namespace Rendlio.Tools.FontProfiles;

/// <summary>One parsed invocation of <c>font-profiles</c>.</summary>
/// <param name="Verb">The verb.</param>
/// <param name="Profile">The profile named by <c>--profile</c>, or null.</param>
/// <param name="Directory">The directory named by <c>--dir</c>, or null.</param>
/// <param name="Sources">The directories named by <c>--from</c>, in the order given.</param>
/// <param name="RepoRootOverride">The value of <c>--repo-root</c>, or null.</param>
internal sealed record Invocation(
    string Verb,
    string? Profile,
    string? Directory,
    IReadOnlyList<string> Sources,
    string? RepoRootOverride);

/// <summary>
/// The <c>font-profiles</c> grammar, parsed and rejected in one place.
/// </summary>
/// <remarks>
/// Hand-rolled for the reason every gate in <c>tools/</c> is: a command-line package would be a
/// dependency in a licence gate's own dependency graph, and the grammar is four verbs and four
/// options. A line that does not parse is an infrastructure error and never a verdict — the tool
/// judged nothing.
/// </remarks>
internal static class CommandLine
{
    /// <summary>Verify a materialised profile directory against its lock.</summary>
    internal const string VerifyVerb = "verify";

    /// <summary>Record a profile's lock from font files already on this machine.</summary>
    internal const string RecordVerb = "record";

    /// <summary>Resolve a locked profile out of local directories and materialise it.</summary>
    internal const string BindVerb = "bind";

    /// <summary>Print the FS-13 §2.5 font-list hash of a lock or a directory.</summary>
    internal const string HashListVerb = "hash-list";

    /// <summary>Every verb, in the order the usage text prints them.</summary>
    internal static readonly string[] Verbs = [VerifyVerb, RecordVerb, BindVerb, HashListVerb];

    /// <summary>What one parse produced.</summary>
    /// <param name="Invocation">The invocation, or null.</param>
    /// <param name="UsageError">Why the line did not parse, or null.</param>
    internal sealed record Result(Invocation? Invocation, string? UsageError);

    /// <summary>Parses a command line.</summary>
    /// <param name="args">The arguments, without the program name.</param>
    /// <returns>The invocation, or the reason there is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
    internal static Result Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length == 0)
        {
            return Failed("no verb given");
        }

        string verb = args[0];
        if (!Verbs.Contains(verb, StringComparer.Ordinal))
        {
            return Failed($"'{verb}' is not one of {string.Join(", ", Verbs)}");
        }

        string? profile = null;
        string? directory = null;
        string? repoRoot = null;
        var sources = new List<string>();

        for (int i = 1; i < args.Length; i++)
        {
            string option = args[i];
            switch (option)
            {
                case "--profile":
                    if (!TryValue(args, ref i, out string? value))
                    {
                        return Failed("--profile needs a value");
                    }

                    if (profile is not null)
                    {
                        return Failed("--profile is given twice");
                    }

                    profile = value;
                    break;

                case "--dir":
                    if (!TryValue(args, ref i, out value))
                    {
                        return Failed("--dir needs a value");
                    }

                    if (directory is not null)
                    {
                        return Failed("--dir is given twice");
                    }

                    directory = value;
                    break;

                case "--from":
                    if (!TryValue(args, ref i, out value))
                    {
                        return Failed("--from needs a value");
                    }

                    sources.Add(value);
                    break;

                case "--repo-root":
                    if (!TryValue(args, ref i, out value))
                    {
                        return Failed("--repo-root needs a value");
                    }

                    if (repoRoot is not null)
                    {
                        return Failed("--repo-root is given twice");
                    }

                    repoRoot = value;
                    break;

                default:
                    return Failed($"'{verb}' takes no option '{option}'");
            }
        }

        if (verb is RecordVerb or BindVerb && sources.Count == 0)
        {
            return Failed($"'{verb}' needs at least one --from <dir>");
        }

        if (verb is VerifyVerb or RecordVerb or BindVerb && profile is null)
        {
            return Failed($"'{verb}' needs --profile <name>");
        }

        if (verb == HashListVerb && profile is null && directory is null)
        {
            return Failed("'hash-list' needs --profile <name> or --dir <dir>");
        }

        // An option a verb does not use is refused rather than dropped. The grammar already says
        // so for an option it has never heard of, and an operator who typed `record --dir out`, or
        // asked `hash-list` for both a profile and a directory, is owed the same sentence: silently
        // preferring one of the two answers a question that was not the one asked.
        if (verb is VerifyVerb or HashListVerb && sources.Count > 0)
        {
            return Failed($"'{verb}' takes no --from");
        }

        if (verb == RecordVerb && directory is not null)
        {
            return Failed($"'{RecordVerb}' takes no --dir; it writes {FontProfile.LockPath("<profile>")}");
        }

        if (verb == HashListVerb && profile is not null && directory is not null)
        {
            return Failed("'hash-list' takes --profile <name> or --dir <dir>, not both");
        }

        return new Result(new Invocation(verb, profile, directory, sources, repoRoot), null);
    }

    private static Result Failed(string reason) => new(null, Message.Tool + ": " + reason);

    private static bool TryValue(string[] args, ref int index, [NotNullWhen(true)] out string? value)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            value = null;
            return false;
        }

        value = args[++index];
        return true;
    }
}
