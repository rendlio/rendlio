using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>
/// Everything about one battery run that FS-13 §1.8 forbids an aggregate to carry.
/// </summary>
/// <param name="RelativePaths">Every relative path the ledger holds, forward-slashed.</param>
/// <param name="DirectoryRoot">The <c>--dir</c> root, as the command line gave it.</param>
/// <param name="StoreRoot">The registered confidential store's root.</param>
/// <param name="RunId">The run id, which is a digest of the population and is allowed through.</param>
/// <param name="Seed">The <c>--seed</c> value, which is the operator's own and is allowed through.</param>
/// <param name="MachineName">This machine's name, or null when the run named none.</param>
/// <param name="UserName">This account's name, or null when the run named none.</param>
internal sealed record BatteryIdentities(
    IReadOnlyList<string> RelativePaths,
    string DirectoryRoot,
    string StoreRoot,
    string RunId,
    string Seed,
    string? MachineName,
    string? UserName);

/// <summary>
/// FS-13 §1.8's leak guard: nothing that identifies a file, a directory, a machine or an account
/// reaches an aggregate.
/// </summary>
/// <remarks>
/// <para><strong>Why this is stronger than <see cref="ConfidentialIsolation"/> rather than a second
/// spelling of it.</strong> §1.6's guard admits a confidential id at a destination the store
/// contains — the id is the whole point of a corpus entry, and the store is where such a reference
/// may live. §1.8's population has no id at all, and its aggregate is the one artefact of a battery
/// run that is meant to be kept and read by others: <c>&lt;dataset&gt;-&lt;runId&gt;</c> is recorded
/// among the maintainers' unpublished fidelity-battery records. So the rule here is not "not outside the store" but "not at all", and it
/// holds at every destination, including one inside the store.</para>
/// <para><strong>Six arms, and each is a thing a committed aggregate over a third-party population
/// must not carry.</strong> A handle, a ledger path, a digest, the dataset root, the store root, and
/// the machine or account the run was on. The set is made stronger by what §1.8's aggregate
/// <em>is</em>: it carries no per-file row of any kind, so every one of these is a structural
/// impossibility rather than a value that has to be redacted — and this guard is what turns
/// "impossible" into "checked".</para>
/// <para><strong>Two values are allowed through, and both are named.</strong> The run id, because it
/// is a digest of the whole population and the aggregate is about a run; and the seed, because it is
/// what the operator typed. A seed chosen to be some file's digest is the operator publishing their
/// own choice, which is not a leak this guard can tell from a legitimate one — and is worth stating
/// rather than defending against.</para>
/// <para><strong>Every text arm has a length floor, and the floor is a real limit rather than a
/// convenience.</strong> A one-character path segment, a root spelled <c>/</c> and a machine called
/// <c>A</c> all occur in ordinary prose, so a guard that searched for them would refuse every
/// aggregate ever written and would be switched off within a day. Below the floor an arm does not
/// run and the others still do; what the floor costs is stated here rather than discovered.</para>
/// </remarks>
internal static class BatteryLeakGuard
{
    /// <summary>
    /// The shortest run of hexadecimal characters read as a digest.
    /// </summary>
    /// <remarks>
    /// Sixteen, which is the shortest SHA-256 prefix anyone truncates to, and above every count an
    /// aggregate can carry: a file count of sixteen digits is not producible from a population
    /// bounded by a file system. A lower floor would start refusing ordinary numbers, and a higher
    /// one would let a truncated digest through. FS-13 §1.8's run id is twelve characters precisely
    /// so that it sits below this line.
    /// </remarks>
    internal const int DigestRunLength = 16;

    /// <summary>
    /// The shortest path, root, machine or account name this guard searches for.
    /// </summary>
    /// <remarks>
    /// Four characters. Below it the string is indistinguishable from prose — <c>/</c>, <c>C:\</c>,
    /// a two-letter directory — and an arm that matched it would fire on every document.
    /// </remarks>
    internal const int ShortestIdentity = 4;

    /// <summary>
    /// The first thing in a piece of text that FS-13 §1.8 will not let out, or null.
    /// </summary>
    /// <param name="text">Everything about to be written or printed, in one piece.</param>
    /// <param name="identities">What this run must not disclose.</param>
    /// <returns>A clause naming which arm fired, or null.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <para>Checked over the whole artefact in one piece rather than line by line, for
    /// <see cref="ConfidentialIsolation"/>'s reason: a document is written once, and a value split
    /// across two lines by an indenting writer would pass a line-at-a-time check.</para>
    /// <para><strong>The clause never quotes what it found.</strong> The refusal goes to stderr,
    /// which is a log: a diagnostic that printed the leaked path would move the leak from the
    /// artefact into the log. What it says is which arm fired and how long the value was, which is
    /// enough to find the line in an artefact the operator has in front of them.</para>
    /// </remarks>
    internal static string? Find(string text, BatteryIdentities identities)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(identities);

        if (Handle(text) is { } handle)
        {
            return "the handle " + handle + ", which is a position in this run's ledger";
        }

        foreach (string relativePath in identities.RelativePaths)
        {
            if (Occurs(text, relativePath))
            {
                return "a ledger path, " + Length(relativePath);
            }

            if (Occurs(text, LastSegment(relativePath)))
            {
                return "a ledger file name, " + Length(LastSegment(relativePath));
            }
        }

        if (Digest(text, identities) is { } digest)
        {
            return "a " + Length(digest) + " hexadecimal run, which is the shape of a file digest";
        }

        if (Occurs(text, identities.DirectoryRoot))
        {
            return "the --dir root, " + Length(identities.DirectoryRoot);
        }

        if (Occurs(text, identities.StoreRoot))
        {
            return "the confidential store's root, " + Length(identities.StoreRoot);
        }

        if (identities.MachineName is { } machine && Occurs(text, machine))
        {
            return "the machine name, " + Length(machine);
        }

        return identities.UserName is { } user && Occurs(text, user)
            ? "the account name, " + Length(user)
            : null;
    }

    /// <summary>
    /// Refuses to let <paramref name="text"/> leave this run if it carries a file identity.
    /// </summary>
    /// <param name="text">Everything about to be written or printed, in one piece.</param>
    /// <param name="destination">Where it was about to go, named the way a diagnostic names it.</param>
    /// <param name="identities">What this run must not disclose.</param>
    /// <returns>The HRN022 diagnostic, or null when the text may leave.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static HarnessDiagnostic? Check(
        string text,
        string destination,
        BatteryIdentities identities)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(identities);

        return Find(text, identities) is { } found ? Hrn.BatteryLeak(destination, found) : null;
    }

    /// <summary>The first <c>BAT-nnnn</c> handle in a piece of text, or null.</summary>
    /// <remarks>
    /// The handle is the one arm whose value the clause does quote, and it may: a handle is a
    /// position in a ledger and says nothing about a file to anyone who does not hold that ledger —
    /// which is the whole argument for handles existing.
    /// </remarks>
    private static string? Handle(string text)
    {
        int index = text.IndexOf(BatteryPopulation.HandlePrefix, StringComparison.Ordinal);
        while (index >= 0)
        {
            int end = index + BatteryPopulation.HandlePrefix.Length + BatteryPopulation.HandleDigits;
            if (end <= text.Length && BatteryPopulation.IsHandle(text[index..end]))
            {
                return text[index..end];
            }

            index = text.IndexOf(BatteryPopulation.HandlePrefix, index + 1, StringComparison.Ordinal);
        }

        return null;
    }

    /// <summary>The first maximal hexadecimal run of digest length, or null.</summary>
    /// <remarks>
    /// Maximal, so what is measured is the whole token rather than the first sixteen characters of
    /// it: the two allowed values are compared against the whole token, and a run id embedded in a
    /// longer hexadecimal string is not the run id.
    /// </remarks>
    private static string? Digest(string text, BatteryIdentities identities)
    {
        int start = 0;
        while (start < text.Length)
        {
            if (!Uri.IsHexDigit(text[start]))
            {
                start++;
                continue;
            }

            int end = start;
            while (end < text.Length && Uri.IsHexDigit(text[end]))
            {
                end++;
            }

            string run = text[start..end];
            if (run.Length >= DigestRunLength
                && !string.Equals(run, identities.RunId, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(run, identities.Seed, StringComparison.Ordinal))
            {
                return run;
            }

            start = end;
        }

        return null;
    }

    /// <summary>
    /// Whether an identity occurs, under either separator convention, case-insensitively.
    /// </summary>
    /// <remarks>
    /// Both spellings because a path reaches an artefact through several writers and not all of them
    /// normalise; case-insensitively because this guard must fail CLOSED, and matching more strings
    /// than the file system would is the safe direction here — the opposite of
    /// <c>ConfidentialStore.Contains</c>, which asks whether two spellings name one file and
    /// therefore has to answer the way the platform does.
    /// </remarks>
    private static bool Occurs(string text, string identity) =>
        identity.Length >= ShortestIdentity
            && (text.Contains(identity.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)
                || text.Contains(identity.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase));

    private static string LastSegment(string relativePath)
    {
        int slash = relativePath.LastIndexOf('/');
        return slash < 0 ? relativePath : relativePath[(slash + 1)..];
    }

    private static string Length(string value) =>
        value.Length.ToString(CultureInfo.InvariantCulture) + " characters long";
}
