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
    /// <param name="advice">The sentence saying which rule refused it — see <see cref="Advice"/>.</param>
    internal ConfidentialIsolationException(string reference, string destination, string advice)
        : base("Confidential reference '" + reference + "' was about to be written to " + destination + ".")
    {
        Reference = reference;
        Destination = destination;
        Advice = advice;
    }

    /// <summary>The confidential id or path.</summary>
    internal string Reference { get; }

    /// <summary>Where it was about to be written.</summary>
    internal string Destination { get; }

    /// <summary>
    /// The sentence printed under the HRN008 line, saying which rule refused this write.
    /// </summary>
    /// <remarks>
    /// Carried on the exception rather than composed where it is caught, because the two modes give
    /// different advice and only the thrower knows which one it was in: "this machine is not the
    /// registered confidential store" is true of a public run and false on the registered machine,
    /// where the correct advice names the store the destination is outside of.
    /// </remarks>
    internal string Advice { get; }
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
/// <para><strong>Which artefacts are public is now a question, and the answer is the
/// destination.</strong> Until 2026-11-28 it was not: §1.6's confidential runner did not exist — its
/// storage hardening is FS-13 <c>OPEN-5</c>, which had to be signed off before the first confidential
/// file could be accepted at all — so "outside the confidential paths" was everywhere and the guard
/// was unconditional. <c>OPEN-5</c> is signed off for the operator's workstation (RE-1274), so a run
/// can be told which it is, and the guard is conditional in the one direction the sign-off
/// licenses: on the registered machine, a stdout verdict may carry a <c>CNF-</c> id and an artefact
/// may carry one <em>when its path is inside the store</em>. Everywhere else — every other machine,
/// and every path outside the store on that one — nothing moves. That keeps the strict reading where
/// it was load-bearing: <c>data/benchmarks/</c> is not inside the store, so §5's aggregate still
/// counts confidential files and names none of them, by the same guard rather than by a second
/// rule.</para>
/// <para><strong>Diagnostics are exempt, and that is FS-13 <c>OPEN-15</c>.</strong> stderr carries
/// the HRN diagnostics, and FS-13 §1.3 requires a failing sidecar to be named — including one in the
/// confidential tier, which is the only way a broken confidential entry can be fixed at all. HRN008's
/// own message template names the offending id, so the FS already accepts an id in a diagnostic.
/// Verdicts and artefacts are what this guard covers. The exemption stays on the PUBLIC side too,
/// now that it could have been withdrawn: a misfiled confidential entry has to be nameable to be
/// fixed, and the template names the id.</para>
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
    internal static void Assert(string text, string destination) =>
        Assert(IsolationPolicy.Public, text, destination, destinationPath: null);

    /// <summary>
    /// Refuses to let <paramref name="text"/> reach <paramref name="destination"/> if the policy does
    /// not admit a confidential reference there.
    /// </summary>
    /// <param name="policy">What FS-13 §1.6 permits this run.</param>
    /// <param name="text">Everything about to be written, in one piece.</param>
    /// <param name="destination">Where it is about to go, for the diagnostic.</param>
    /// <param name="destinationPath">
    /// The file it is about to be written to, or <see langword="null"/> when the destination is not
    /// a file — the stdout verdict, in every caller. A verdict is admitted in confidential mode and a
    /// file is admitted only when the store contains it.
    /// </param>
    /// <exception cref="ArgumentNullException">Any argument other than the path is null.</exception>
    /// <exception cref="ConfidentialIsolationException">The text carries a refused reference.</exception>
    /// <remarks>
    /// The scan is the same in both modes and the policy decides only what to do with what it finds,
    /// so a confidential run is not a run with the guard switched off: the reference is still located
    /// by shape, and a store-bound artefact is the one destination that does not raise.
    /// </remarks>
    internal static void Assert(
        IsolationPolicy policy,
        string text,
        string destination,
        string? destinationPath)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(destination);

        if (Find(text) is not { } reference)
        {
            return;
        }

        if (policy.IsConfidential
            && (destinationPath is null || policy.AdmitsArtefactAt(destinationPath)))
        {
            return;
        }

        throw new ConfidentialIsolationException(reference, destination, Advice(policy));
    }

    /// <summary>
    /// The refusal for a reference that may not leave this run <em>whatever</em> the mode — the
    /// exception, for the caller to throw.
    /// </summary>
    /// <param name="policy">The run's policy, for the advice the refusal carries.</param>
    /// <param name="reference">The confidential id or path being refused.</param>
    /// <param name="destination">Where it was about to go, named the way a diagnostic names it.</param>
    /// <returns>The exception. It is returned rather than thrown so the call site reads as a throw.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// <see cref="Assert(IsolationPolicy, string, string, string?)"/> asks whether the policy admits
    /// a reference at a destination; this is for the callers that have already decided it does not —
    /// the ones keyed on the ENTRY rather than on the text, where a confidential entry outside the
    /// registered store is refused on every machine. Same exception, same diagnostic, same exit:
    /// what differs is only that the caller knew the answer without scanning for it.
    /// </remarks>
    internal static ConfidentialIsolationException Refused(
        IsolationPolicy policy,
        string reference,
        string destination)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(destination);

        return new ConfidentialIsolationException(reference, destination, Advice(policy));
    }

    /// <summary>The sentence a refusal is explained by, in the mode the refusal happened in.</summary>
    /// <param name="policy">The run's policy.</param>
    /// <returns>One sentence for stderr.</returns>
    private static string Advice(IsolationPolicy policy) =>
        policy.Store is { } store
            ? "FS-13 §1.6 admits a confidential reference in an artefact only inside the registered"
                + " store at '" + store.Root.Replace('\\', '/') + "', and this destination is"
                + " outside it. " + ConfidentialRunnerMode.RecordPath + " §1 records the store; §2"
                + " restates what may leave it."
            : "FS-13 §1.6 keeps confidential files out of every public log, artefact and scoreboard"
                + " row, and this machine is not the registered confidential store ("
                + ConfidentialRunnerMode.RecordPath + ").";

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
    internal static void WriteLines(TextWriter writer, IReadOnlyList<string> lines) =>
        WriteLines(IsolationPolicy.Public, writer, lines);

    /// <summary>Writes a whole verdict, having checked all of it against the run's policy first.</summary>
    /// <param name="policy">What FS-13 §1.6 permits this run.</param>
    /// <param name="writer">The channel — stdout, in every caller.</param>
    /// <param name="lines">Every line the verdict is made of.</param>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <exception cref="ConfidentialIsolationException">A line carries a refused reference.</exception>
    internal static void WriteLines(
        IsolationPolicy policy,
        TextWriter writer,
        IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(lines);

        Assert(policy, string.Join("\n", lines), Verdict, destinationPath: null);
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
