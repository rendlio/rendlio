using Rendlio.Tools.GenFeatures;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The set of ids <c>spec/features.yaml</c> declares — what FS-13 §1.3 rule 3 checks every corpus
/// feature tag against.
/// </summary>
/// <remarks>
/// <para><strong>The registry's own loader, not a second parser.</strong> This is the one place the
/// harness reaches into <c>tools/gen-features</c>, and it is the arrangement
/// <c>tools/sec-status</c> already uses for the same file. Two parsers of the registry would
/// eventually disagree, and the day they did, a corpus file would be failed for a tag that is
/// plainly there — a diagnostic that sends whoever reads it looking in the wrong file.</para>
/// <para><strong>Every entry, not just the engine-scoped ones.</strong> Rule 3 says the tag must
/// exist in <c>spec/features.yaml</c>; the generator's <c>scope: service</c> filter is about which
/// ids become C# constants, which is a different question. Narrowing the set here would reject a tag
/// the FS's own words accept.</para>
/// <para><strong>The milestone travels with the id.</strong> FS-13 §1.7 states its coverage
/// requirement per milestone — "every feature ID with milestone M1" — so the set of ids is not
/// enough to answer it. The token is carried across verbatim rather than parsed into an enum here:
/// the vocabulary is <c>spec/features.yaml</c>'s (<c>M1 | M1S | M2 | M4 | M5 | M6 | OUT</c>) and
/// <c>gen-features</c> is the gate that validates it, so a second opinion about which tokens exist
/// would be the second parser this file exists to avoid.</para>
/// </remarks>
internal static class FeatureRegistry
{
    /// <summary>The outcome of one read.</summary>
    /// <param name="Ids">Every declared id, or null when the registry could not be read.</param>
    /// <param name="Findings">
    /// The loader's own GEN/REG lines, verbatim. A malformed registry is an infrastructure error
    /// (harness exit code 2): the corpus has not been judged, and <c>gen-features validate</c> is
    /// the gate that owns those findings.
    /// </param>
    /// <param name="Milestones">
    /// Every declared id paired with its <c>milestone:</c> token, in the file's order — what FS-13
    /// §1.7's coverage requirement is stated against. Empty when the registry could not be read.
    /// </param>
    internal sealed record Result(
        IReadOnlySet<string>? Ids,
        IReadOnlyList<string> Findings,
        IReadOnlyList<(string Id, string Milestone)> Milestones);

    /// <summary>Reads the registry.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The ids, or the reasons they could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        RegistryLoader.Result loaded = RegistryLoader.Load(repoRoot);
        if (loaded.Registry is null)
        {
            return new Result(
                null,
                [.. loaded.Findings.Order(FindingComparer.Instance).Select(finding => finding.Text)],
                []);
        }

        return new Result(
            loaded.Registry.Entries.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal),
            [],
            [.. loaded.Registry.Entries.Select(entry => (entry.Id, entry.Milestone))]);
    }
}
