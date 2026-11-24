using Rendlio.Harness.Pipeline;
using Rendlio.Tools.GenFeatures;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The two run-wide inputs RUBRIC §8 needs before any file is judged: the release under test, and
/// the milestone every registered feature id carries.
/// </summary>
/// <remarks>
/// <para><strong>Composed once per run, ahead of the first file.</strong> The registry is one file
/// and the release is one pin; reading them per entry would be a hundred reads of one answer, and —
/// worse — would let a corpus be scored under two boundaries if the file moved under the run.</para>
/// <para><strong>A registry that will not read stops the run before it scores.</strong> Without the
/// milestones there is no <em>O(f)</em>, and a run that quietly treated every obligation as met
/// would report a clean corpus on the strength of a file it could not open. That is an
/// infrastructure error (FS-13 §4.2 exit 2) and not a gate failure: the corpus has said
/// nothing.</para>
/// </remarks>
/// <param name="Release">RUBRIC §8's release under test, from <c>release</c> in the harness config.</param>
/// <param name="Beyond">The milestone tokens beyond it — see <see cref="HonestFlagging.Beyond"/>.</param>
/// <param name="MilestoneOf">Every registered feature id paired with its milestone token.</param>
internal sealed record HonestFlaggingPolicy(
    string Release,
    IReadOnlySet<string> Beyond,
    IReadOnlyDictionary<string, string> MilestoneOf)
{
    /// <summary>The outcome of composing the policy.</summary>
    /// <param name="Policy">The policy, or null when the registry could not be read.</param>
    /// <param name="Findings">The registry loader's own lines, verbatim, when it could not be read.</param>
    internal sealed record Result(HonestFlaggingPolicy? Policy, IReadOnlyList<string> Findings);

    /// <summary>Composes the policy for one run.</summary>
    /// <param name="repoRoot">Absolute repo root — where <c>spec/features.yaml</c> lives.</param>
    /// <param name="release">The release under test, already validated by the config reader.</param>
    /// <returns>The policy, or the reasons there is not one.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="release"/> is not one of the registry's milestones. The config reader rejects
    /// such a value, so reaching this is a caller that assembled a <see cref="HarnessConfig"/> by
    /// hand.
    /// </exception>
    internal static Result Load(string repoRoot, string release)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(release);

        FeatureRegistry.Result registry = FeatureRegistry.Load(repoRoot);
        if (registry.Ids is null)
        {
            return new Result(null, registry.Findings);
        }

        // The registry's own ordered vocabulary, not a list restated here: FS-00 §7 fixes the seven
        // tokens and `gen-features` is the gate that validates them, so the boundary moves with that
        // file rather than with an opinion in this one.
        return new Result(
            new HonestFlaggingPolicy(
                release,
                HonestFlagging.Beyond(release, RegistryAreas.Milestones),
                registry.Milestones.ToDictionary(
                    static entry => entry.Id,
                    static entry => entry.Milestone,
                    StringComparer.Ordinal)),
            []);
    }

    /// <summary>
    /// <em>O(f)</em> for one file's sidecar tags, and the tags no registry entry declares.
    /// </summary>
    /// <param name="tags">The sidecar's <c>features</c> list.</param>
    /// <returns>The obligations, and the unregistered tags the caller owes an <c>HRN006</c> for.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tags"/> is null.</exception>
    internal (IReadOnlyList<string> Obligations, IReadOnlyList<string> UnknownTags) Select(
        IReadOnlyList<string> tags) =>
        HonestFlagging.Select(tags, MilestoneOf, Beyond);
}
