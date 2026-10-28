namespace Rendlio.Harness.Cli;

/// <summary>
/// A confidential id or path was about to be written somewhere FS-13 §1.6 does not allow one.
/// </summary>
/// <remarks>
/// An exception rather than a returned finding, and deliberately so: the guard has to stop the
/// write, and a caller that can carry on past a returned <see langword="false"/> is a caller that
/// will one day carry on past it. <see cref="Program"/> catches this ahead of its own catch-all and
/// turns it into HRN008 under exit code 1 — a gate over the corpus said no — rather than into the
/// stack trace an unforeseen exception gets.
/// </remarks>
internal sealed class ConfidentialIsolationException : Exception
{
    /// <summary>Creates the exception for one refused write.</summary>
    /// <param name="reference">The confidential id or path that was about to be written.</param>
    /// <param name="destination">Where it was about to go, named the way a diagnostic names it.</param>
    internal ConfidentialIsolationException(string reference, string destination)
        : base("Confidential reference '" + reference + "' was about to be written to " + destination + ".")
    {
        Reference = reference;
        Destination = destination;
    }

    /// <summary>The confidential id or path.</summary>
    internal string Reference { get; }

    /// <summary>Where it was about to be written.</summary>
    internal string Destination { get; }
}

/// <summary>
/// FS-13 §1.6's isolation, as a check every public write passes through: a <c>CNF-</c> id and a
/// <c>confidential/</c> path may not leave this process into a verdict or an artefact.
/// </summary>
/// <remarks>
/// <para><strong>What §1.6 asks for.</strong> Confidential files "never appear in public CI logs,
/// artefacts, or the scoreboard", scoreboard aggregates may carry them "only as counts inside
/// aggregate percentages, never per-file rows", and any invocation that would copy one outside the
/// confidential paths "aborts with HRN008". So the guard is on the way <em>out</em>, over the bytes
/// about to be written, rather than a rule about which directories a verb may read: a per-file row
/// naming <c>CNF-0007</c> is the breach whether the id came from a tier directory, from a sidecar,
/// or from a coverage matrix that should have counted it and instead named it.</para>
/// <para><strong>Every artefact this build writes is a public one.</strong> §1.6's confidential
/// runner does not exist yet — its storage hardening is FS-13 <c>OPEN-5</c> and has to be signed off
/// before the first confidential file is accepted at all, so M1 onboards none. Until there is a
/// runner that can be told apart from a public one, "outside the confidential paths" is everywhere,
/// and the guard is unconditional. That is the strict reading, and it is the safe one: the failure
/// it prevents is irreversible, and the cost of being wrong in this direction is a run that stops.
/// </para>
/// <para><strong>Diagnostics are exempt, and that is FS-13 <c>OPEN-15</c>.</strong> stderr carries
/// the HRN diagnostics, and FS-13 §1.3 requires a failing sidecar to be named — including one in the
/// confidential tier, which is the only way a broken confidential entry can be fixed at all. HRN008's
/// own message template names the offending id, so the FS already accepts an id in a diagnostic.
/// Verdicts and artefacts are what this guard covers.</para>
/// <para><strong>Scanned by shape, not by a list of known ids.</strong> The harness has no list of
/// confidential ids — that is the point of the redacted index (§1.2) — so the check is the id
/// grammar of §1.3, <c>CNF-</c> plus four digits, and the tier directory name of §1.2. A guard that
/// needed to be told which ids are confidential would be a guard that fails open on the first one
/// nobody told it about.</para>
/// </remarks>
internal static class ConfidentialIsolation
{
    /// <summary>The tier prefix FS-13 §1.2 gives confidential ids.</summary>
    internal const string IdPrefix = "CNF-";

    /// <summary>How a stdout verdict is named when the guard refuses one.</summary>
    internal const string Verdict = "the run's verdict on stdout";

    /// <summary>Digits following the prefix in an id (FS-13 §1.3: <c>^(PUB|CNF)-\d{4}$</c>).</summary>
    private const int IdDigits = 4;

    /// <summary>The confidential tier's path segment, as a diagnostic or a report would write it.</summary>
    private static readonly string[] TierSegments =
    [
        CorpusScanner.ConfidentialTierDirectory + "/",
        CorpusScanner.ConfidentialTierDirectory + "\\",
    ];

    /// <summary>
    /// Refuses to let <paramref name="text"/> reach a public destination if it carries a confidential
    /// reference.
    /// </summary>
    /// <param name="text">Everything about to be written, in one piece.</param>
    /// <param name="destination">Where it is about to go, for the diagnostic.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ConfidentialIsolationException">The text carries a confidential reference.</exception>
    /// <remarks>
    /// Checked over the whole artefact in one piece rather than line by line, because a JSON document
    /// is written once and an id split across two lines by an indenting writer would pass a
    /// line-at-a-time check.
    /// </remarks>
    internal static void Assert(string text, string destination)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(destination);

        if (Find(text) is { } reference)
        {
            throw new ConfidentialIsolationException(reference, destination);
        }
    }

    /// <summary>Writes a whole verdict to a public channel, having checked all of it first.</summary>
    /// <param name="writer">The channel — stdout, in every caller.</param>
    /// <param name="lines">Every line the verdict is made of.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ConfidentialIsolationException">A line carries a confidential reference.</exception>
    /// <remarks>
    /// All of it is checked before any of it is written, so a refused run has written nothing rather
    /// than the rows that happened to come before the offending one. The same reason the report is
    /// checked as a whole document.
    /// </remarks>
    internal static void WriteLines(TextWriter writer, IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(lines);

        Assert(string.Join("\n", lines), Verdict);
        foreach (string line in lines)
        {
            writer.WriteLine(line);
        }
    }

    /// <summary>
    /// The first confidential reference in a piece of text, or <see langword="null"/> when there is
    /// none.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The id or path segment found, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    internal static string? Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // The id first, because it is the more specific of the two and it is what HRN008's message
        // template asks for: "Confidential file {id} referenced outside …". A tier path reported in
        // its place would render as "Confidential file confidential/", which names nothing.
        //
        // Hand-scanned rather than by Regex, the reason CorpusValidator.IsWellFormedId gives: the
        // shape is four characters and four digits, and a regex in this tree is a decision with a
        // timeout policy attached to it.
        int index = text.IndexOf(IdPrefix, StringComparison.Ordinal);
        while (index >= 0)
        {
            if (HasIdDigitsAt(text, index + IdPrefix.Length))
            {
                return text.Substring(index, IdPrefix.Length + IdDigits);
            }

            index = text.IndexOf(IdPrefix, index + 1, StringComparison.Ordinal);
        }

        // A path into the tier with no id in it — a stray file, a directory listing — is still the
        // confidential tree appearing somewhere it should not.
        foreach (string segment in TierSegments)
        {
            if (text.Contains(segment, StringComparison.Ordinal))
            {
                return CorpusScanner.ConfidentialTierDirectory + "/";
            }
        }

        return null;
    }

    /// <summary>Whether an id of the FS-13 §1.3 shape is confidential.</summary>
    /// <param name="id">A corpus id.</param>
    /// <returns><see langword="true"/> when it carries the confidential prefix.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    internal static bool IsConfidentialId(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return id.StartsWith(IdPrefix, StringComparison.Ordinal);
    }

    private static bool HasIdDigitsAt(string text, int start)
    {
        if (start + IdDigits > text.Length)
        {
            return false;
        }

        for (int offset = 0; offset < IdDigits; offset++)
        {
            if (!char.IsAsciiDigit(text[start + offset]))
            {
                return false;
            }
        }

        return true;
    }
}
