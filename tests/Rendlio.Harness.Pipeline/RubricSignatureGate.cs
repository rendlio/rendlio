using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// <c>docs/RUBRIC.md</c>'s own version, read out of its header.
/// </summary>
/// <remarks>
/// <para><strong>Parsed, never hard-coded.</strong> FS-13 §3.1 types <c>RubricVersion</c> "from
/// docs/RUBRIC.md header", and that is a stronger requirement than it looks: the rubric is signed
/// before results exist and amended only by a version bump plus re-signature (RUBRIC §12), so the
/// version is the one field of a <c>score.json</c> that says which document the verdict was
/// computed under. A constant here would keep answering <c>1.0.0</c> after the document moved, and
/// every score emitted in between would claim a rubric nobody signed.</para>
/// <para><strong>One reader in the family.</strong> <c>tests/Rendlio.Harness.Cli</c> reaches this
/// project and uses it rather than parsing the header a second time; the suites that hold the
/// committed config against the committed document read it through here too.</para>
/// </remarks>
internal static class RubricDocument
{
    /// <summary>The rubric, as the repo names it.</summary>
    internal const string RelativePath = "docs/RUBRIC.md";

    /// <summary>The header line's opening, verbatim from the document.</summary>
    internal const string VersionPrefix = "**Version:**";

    /// <summary>The separator the header puts between its fields.</summary>
    internal const string HeaderSeparator = "·";

    /// <summary>What one read produced.</summary>
    /// <param name="Version">The version, or null when the header does not state one.</param>
    /// <param name="Failure">Why there is not one, or null on success.</param>
    internal sealed record Result(string? Version, string? Failure);

    /// <summary>Reads the version out of the committed rubric.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The version, or the reason there is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Version(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string path = Path.Combine(repoRoot, RelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path))
        {
            return new Result(null, RelativePath + " is missing");
        }

        try
        {
            return Read(File.ReadAllText(path));
        }
        catch (IOException ex)
        {
            return new Result(null, RelativePath + " cannot be read — " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new Result(null, RelativePath + " cannot be read — " + ex.Message);
        }
    }

    /// <summary>Reads the version out of the rubric's text. Exposed so the tests can drive it.</summary>
    /// <param name="markdown">The document.</param>
    /// <returns>The version, or the reason there is not one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is null.</exception>
    /// <remarks>
    /// The first <c>**Version:**</c> line, up to the header's separator. Rejecting rather than
    /// salvaging: a version that is not a dotted run of digits is one no config can be held equal
    /// to, and a run that scored under it would record a string nobody can resolve to a document.
    /// </remarks>
    internal static Result Read(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        string? line = markdown
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .FirstOrDefault(candidate => candidate.StartsWith(VersionPrefix, StringComparison.Ordinal));

        if (line is null)
        {
            return new Result(null, RelativePath + " has no line opening '" + VersionPrefix + "'");
        }

        string rest = line[VersionPrefix.Length..];
        int stop = rest.IndexOf(HeaderSeparator, StringComparison.Ordinal);
        string version = (stop < 0 ? rest : rest[..stop]).Trim();

        return IsVersion(version)
            ? new Result(version, null)
            : new Result(
                null,
                RelativePath + " states version '" + version + "', which is not a dotted run of digits");
    }

    /// <summary>
    /// Whether a token is a version: dot-separated runs of ASCII digits, e.g. <c>1.0.0</c>.
    /// </summary>
    /// <param name="token">The candidate.</param>
    /// <returns><see langword="true"/> when it is one.</returns>
    internal static bool IsVersion(string? token)
    {
        if (token is null || token.Length == 0)
        {
            return false;
        }

        string[] parts = token.Split('.');
        return parts.Length >= 2
            && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit));
    }
}

/// <summary>
/// The permission to emit a <c>score.json</c>, and the rubric version it is emitted under.
/// </summary>
/// <param name="RubricVersion">
/// The version <c>docs/RUBRIC.md</c> states, which is what FS-13 §3.1's <c>RubricVersion</c>
/// records. On a corpus run it is also the version the operator attested to, because the gate
/// refuses when the two disagree.
/// </param>
/// <param name="FixtureOnly">
/// Whether every input was a prepared pair under <c>spec/fixtures/HARNESS/</c>. True is the
/// self-test shape, which is exempt from the signature requirement by construction; false means
/// RUBRIC §12's signature is on record.
/// </param>
/// <remarks>
/// <para><strong>There is no other way to make one.</strong> <see cref="RubricSignatureGate.Check"/>
/// is the only constructor call, and <see cref="ScoreDocument.Compose"/> requires one — so a
/// <c>score.json</c> for a corpus file cannot be composed, let alone written, whenever the rubric is
/// unsigned. The same shape <c>ActiveFontProfile</c> uses on the other gate of FS-13 §2.5: a run
/// that may not score has no value to score with, rather than a boolean somebody has to remember to
/// read.</para>
/// </remarks>
internal sealed record ScoringAuthority(string RubricVersion, bool FixtureOnly);

/// <summary>
/// The rubric-signature gate: no fidelity result over a corpus file may be produced or circulated
/// until RUBRIC §12 is signed and <c>spec/harness-config.yaml</c> records the date.
/// </summary>
/// <remarks>
/// <para><strong>Why this is mechanical and not a note in a README.</strong> The rubric is signed
/// <em>before</em> any fidelity result exists, precisely so that it can never be adjusted to fit
/// one (RUBRIC §Preamble, §12). A rule of that shape is worthless as an instruction: the run that
/// breaks it is the run nobody remembered was forbidden. So the attestation is a value in
/// <c>spec/harness-config.yaml</c> that an operator sets once the signatures exist, and the absence
/// of it is a refusal with FS-13 §4.2's exit code 2 — nothing was judged.</para>
/// <para><strong>It is signed, and this code did not change.</strong> RUBRIC v1.0.0 §12 was signed
/// on 2026-11-27 and the config records the date (RE-1144), so the corpus arm now returns an
/// authority where it used to return a refusal. That is the whole of the difference: the value
/// moved, the gate did not, and nulling the date again re-arms the refusal with no code change —
/// which is what makes this a recorded decision rather than a build-time constant.</para>
/// <para><strong>Two conditions, and they fail differently.</strong> The signature is about
/// <em>whether</em> a corpus may be scored at all. The version match is about <em>which</em>
/// document the score would be computed under, and it is checked on every run, fixture ones
/// included: an attestation naming 1.0.0 while the document reads 1.1.0 is a signature for a
/// rubric that is no longer there, and a fixture verdict computed under a moved rubric is as wrong
/// as a corpus one.</para>
/// <para><strong>The exemption is path-based, and deliberately narrow.</strong> FS-13 §Fixtures'
/// pairs are prepared PDFs committed under <c>spec/fixtures/HARNESS/</c> with no corpus file and no
/// Excel oracle behind them, so scoring one produces no fidelity result about anything. The
/// exemption is granted by where the inputs are — under that directory <em>of the repo the run
/// resolved</em> — rather than by a flag a caller passes, because a flag is the thing a nightly
/// workflow can set by accident.</para>
/// </remarks>
internal static class RubricSignatureGate
{
    /// <summary>The one tree whose inputs are exempt (FS-13 §Fixtures).</summary>
    internal const string FixtureTreeRelativePath = "spec/fixtures/HARNESS";

    /// <summary>What one check produced.</summary>
    /// <param name="Authority">The permission to score, or null when there is none.</param>
    /// <param name="Refusal">
    /// One line naming the gate and what is missing, or null when the run may score.
    /// </param>
    internal sealed record Result(ScoringAuthority? Authority, string? Refusal);

    /// <summary>
    /// Decides whether a run may emit scores.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root — what the fixture exemption is measured against.</param>
    /// <param name="attestedVersion">
    /// <c>rubric.version</c> from <c>spec/harness-config.yaml</c>: the version the operator attested
    /// to.
    /// </param>
    /// <param name="signedDate">
    /// <c>rubric.signedDate</c>: the date RUBRIC §12 was signed, or null while it is not.
    /// </param>
    /// <param name="documentVersion">The version <see cref="RubricDocument"/> read out of the rubric.</param>
    /// <param name="inputs">
    /// Every document this run would score — the oracle and candidate paths of each file. Empty is
    /// refused: a run with nothing to score has no exemption to claim, and a caller that computed an
    /// empty list by mistake would otherwise be granted the corpus authority it never asked for.
    /// </param>
    /// <returns>The authority, or the refusal.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Check(
        string repoRoot,
        string attestedVersion,
        DateOnly? signedDate,
        string documentVersion,
        IReadOnlyList<string> inputs)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(attestedVersion);
        ArgumentNullException.ThrowIfNull(documentVersion);
        ArgumentNullException.ThrowIfNull(inputs);

        if (!string.Equals(attestedVersion, documentVersion, StringComparison.Ordinal))
        {
            return Refused(
                "the harness config attests rubric version '" + attestedVersion + "' and "
                    + RubricDocument.RelativePath + " states '" + documentVersion + "'. A score "
                    + "records the version it was computed under (FS-13 §3.1), and an attestation "
                    + "for a version that is not there is a signature for a different document.");
        }

        if (inputs.Count == 0)
        {
            return Refused(
                "no document was named, so there is nothing to score and no exemption to claim.");
        }

        string[] corpus = [.. inputs.Where(input => !IsFixtureInput(repoRoot, input))];
        if (corpus.Length == 0)
        {
            return new Result(new ScoringAuthority(documentVersion, FixtureOnly: true), null);
        }

        if (signedDate is null)
        {
            return Refused(
                "RUBRIC §12 is unsigned as far as this repository records it — " + ConfigKey
                    + " is null — so no fidelity result over a corpus file may be produced or "
                    + "circulated. " + Named(corpus) + " Set " + ConfigKey + " once the signature "
                    + "exists; runs over " + FixtureTreeRelativePath + "/ do not need it.");
        }

        return new Result(new ScoringAuthority(documentVersion, FixtureOnly: false), null);
    }

    /// <summary>
    /// Whether one document is a prepared pair under the repo's own <c>spec/fixtures/HARNESS/</c>.
    /// </summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="path">The document, absolute or relative to the process's directory.</param>
    /// <returns><see langword="true"/> when it is inside that tree.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// Rooted at the repo the run resolved rather than matched as a substring, so a corpus mirror
    /// that happens to hold a directory called <c>spec/fixtures/HARNESS</c> cannot buy itself the
    /// exemption. Both sides are made absolute first: a relative <c>../../spec/fixtures/HARNESS/x</c>
    /// and the absolute path of the same file are the same input, and a comparison of the two
    /// spellings would say otherwise.
    /// </remarks>
    internal static bool IsFixtureInput(string repoRoot, string path)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(path);

        string tree = Path.GetFullPath(
            Path.Combine(repoRoot, FixtureTreeRelativePath.Replace('/', Path.DirectorySeparatorChar)));
        string full = Path.GetFullPath(path);

        // The trailing separator is what stops `spec/fixtures/HARNESSED/` from matching: without it
        // the prefix test is a string comparison that does not know where a path segment ends.
        return full.StartsWith(tree + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>The config key an operator sets, as a message names it.</summary>
    private const string ConfigKey = "rubric.signedDate in spec/harness-config.yaml";

    /// <summary>
    /// The corpus documents a refusal names, capped so a nightly run's message stays one line.
    /// </summary>
    /// <param name="corpus">The non-exempt inputs.</param>
    /// <returns>The clause naming them.</returns>
    private static string Named(string[] corpus)
    {
        const int Shown = 3;

        string[] first = [.. corpus.Take(Shown).Select(static path => path.Replace('\\', '/'))];
        string rest = corpus.Length > Shown
            ? " and " + (corpus.Length - Shown).ToString(CultureInfo.InvariantCulture) + " more"
            : string.Empty;

        return "Refused for " + string.Join(", ", first) + rest + ".";
    }

    private static Result Refused(string reason) => new(null, "harness: " + reason);
}
