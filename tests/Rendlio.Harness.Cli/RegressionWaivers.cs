using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Rendlio.Harness.Cli;

/// <summary>
/// One recorded regression waiver — FS-13 §4.2 rule 3's third ending for a band regression.
/// </summary>
/// <param name="Id">The corpus file the waiver covers (FS-13 §1.3's id form).</param>
/// <param name="Profile">The one FS-13 §2.5 profile it covers; the other profile is another row.</param>
/// <param name="Rationale">§4.2's "written rationale", non-empty.</param>
/// <param name="Approvers">§4.2's "two maintainers" — at least two distinct names.</param>
/// <param name="Expiry">
/// §4.2's expiry date. The waiver is live on and before this day and dead from the next: "expired
/// waivers fail the run again".
/// </param>
internal sealed record RegressionWaiver(
    string Id,
    string Profile,
    string Rationale,
    IReadOnlyList<string> Approvers,
    DateOnly Expiry)
{
    /// <summary>Whether this waiver still suppresses a regression on a given day.</summary>
    /// <param name="day">The UTC day the run executes on.</param>
    /// <returns><see langword="true"/> while the waiver is live.</returns>
    internal bool IsLiveOn(DateOnly day) => day <= Expiry;
}

/// <summary>
/// Reads <c>spec/corpus-waivers.yaml</c> — FS-13 §4.2 rule 3's recorded waivers.
/// </summary>
/// <remarks>
/// <para><strong>A malformed waiver stops the run rather than being read either way.</strong> §4.2
/// requires two maintainers, a written rationale and an expiry date of every waiver. A row missing
/// one of the three could be read as "no waiver", which fails the run for the regression it covers
/// and hides that a signature was lost; or as "waived", which suppresses a regression nobody signed
/// for. Both are wrong in a way nobody would notice, so the reader hands back findings and the verb
/// exits 2 — nothing was judged. Same discipline, and the same reason, as
/// <see cref="HarnessConfigReader"/> gives for the config it reads beside this one.</para>
/// <para><strong>At least two approvers, not exactly two.</strong> §4.2 writes "requires two
/// maintainers". A third signature is not less authorisation than two, and a ceiling this file
/// invented would be a rule the FS does not state. Distinctness is enforced, because one name
/// written twice is one maintainer.</para>
/// <para><strong>The profile is checked against the config's own list.</strong> A waiver naming
/// <c>ms-font</c> would match no measurement and would sit there looking like protection. Since the
/// two names are §2.5's and the config is what pins them, the reader is given that list rather than
/// carrying a second copy of it.</para>
/// <para><strong>Undeclared keys are refused</strong>, for <see cref="ConfidentialIndex"/>'s reason:
/// a key nobody declared in a committed gate input is a key nobody decided belonged there — and
/// here the likeliest such key is a misspelt <c>expiry</c>, which would otherwise read as a waiver
/// that never expires.</para>
/// </remarks>
internal static class RegressionWaivers
{
    /// <summary>Where the waivers live, repo-relative and forward-slashed.</summary>
    internal const string RelativePath = "spec/corpus-waivers.yaml";

    /// <summary>The only schema version this reader understands.</summary>
    internal const int SupportedVersion = 1;

    /// <summary>The keys the file declares at the top level.</summary>
    internal static readonly string[] TopLevelFields = ["version", "waivers"];

    /// <summary>The keys one waiver declares — FS-13 §4.2 rule 3's three requirements, plus its key.</summary>
    internal static readonly string[] EntryFields =
        ["id", "profile", "rationale", "approvers", "expiry"];

    /// <summary>FS-13 §4.2's "two maintainers", as a number the reader can hold a row to.</summary>
    internal const int MinimumApprovers = 2;

    private static readonly string[] NullTokens = ["", "~", "null", "Null", "NULL"];

    /// <summary>The outcome of one read.</summary>
    /// <param name="Waivers">The rows in file order, or null when the file could not be read.</param>
    /// <param name="Findings">One line per problem, each naming the file.</param>
    internal sealed record Result(IReadOnlyList<RegressionWaiver>? Waivers, IReadOnlyList<string> Findings);

    /// <summary>Reads the waivers from the repo.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <param name="profiles">The FS-13 §2.5 profile names the config pins.</param>
    /// <returns>The waivers, or the reasons there are none.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Load(string repoRoot, IReadOnlyList<string> profiles)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(profiles);

        return LoadFrom(RepoLocator.Absolute(repoRoot, RelativePath), profiles);
    }

    /// <summary>Reads waivers from an absolute path. Exposed so a fixture tree can be driven.</summary>
    /// <param name="path">The document.</param>
    /// <param name="profiles">The FS-13 §2.5 profile names the config pins.</param>
    /// <returns>The waivers, or the reasons there are none.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result LoadFrom(string path, IReadOnlyList<string> profiles)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(profiles);

        if (!File.Exists(path))
        {
            return Failed("is missing; an empty waiver list writes 'waivers: []'");
        }

        try
        {
            return Read(File.ReadAllText(path), profiles);
        }
        catch (IOException ex)
        {
            return Failed("cannot be read — " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failed("cannot be read — " + ex.Message);
        }
    }

    /// <summary>Reads waivers from their text. Exposed so the tests can drive it directly.</summary>
    /// <param name="yaml">The file's text.</param>
    /// <param name="profiles">The FS-13 §2.5 profile names the config pins.</param>
    /// <returns>The waivers, or the reasons there are none.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static Result Read(string yaml, IReadOnlyList<string> profiles)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        ArgumentNullException.ThrowIfNull(profiles);

        YamlMappingNode root;
        try
        {
            var stream = new YamlStream();
            using var reader = new StringReader(yaml);
            stream.Load(reader);

            if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode mapping)
            {
                return Failed("is not a mapping of the documented fields");
            }

            root = mapping;
        }
        catch (YamlException ex)
        {
            return Failed("line " + ex.Start.Line.ToString(CultureInfo.InvariantCulture) + ": " + ex.Message);
        }

        var findings = new List<string>();
        Undeclared(root, TopLevelFields, string.Empty, findings);
        ReadVersion(root, findings);
        List<RegressionWaiver> waivers = ReadWaivers(root, profiles, findings);

        return findings.Count > 0 ? new Result(null, findings) : new Result(waivers, []);
    }

    /// <summary>The waiver covering one file under one profile, or null when none is recorded.</summary>
    /// <param name="waivers">Every recorded waiver.</param>
    /// <param name="id">The corpus id.</param>
    /// <param name="profile">The FS-13 §2.5 profile.</param>
    /// <returns>The waiver, live or expired, or null.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// An EXPIRED waiver is handed back rather than filtered out, and the caller decides. §4.2 makes
    /// expiry a reason a run fails again, which is a thing to report — a waiver silently dropped
    /// here would put the regression back with no line saying the protection had lapsed.
    /// </remarks>
    internal static RegressionWaiver? Find(
        IReadOnlyList<RegressionWaiver> waivers,
        string id,
        string profile)
    {
        ArgumentNullException.ThrowIfNull(waivers);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(profile);

        return waivers.FirstOrDefault(waiver =>
            string.Equals(waiver.Id, id, StringComparison.Ordinal)
            && string.Equals(waiver.Profile, profile, StringComparison.Ordinal));
    }

    private static Result Failed(string reason) => new(null, [Finding(reason)]);

    private static string Finding(string reason) => RelativePath + " " + reason;

    private static void ReadVersion(YamlMappingNode root, List<string> findings)
    {
        string? token = Scalar(root, "version");
        if (token is null)
        {
            findings.Add(Finding("declares no 'version'"));
            return;
        }

        if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int version))
        {
            findings.Add(Finding("has a non-numeric 'version' ('" + token + "')"));
            return;
        }

        if (version != SupportedVersion)
        {
            findings.Add(Finding(
                "declares version " + version.ToString(CultureInfo.InvariantCulture)
                    + "; this harness reads version "
                    + SupportedVersion.ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static List<RegressionWaiver> ReadWaivers(
        YamlMappingNode root,
        IReadOnlyList<string> profiles,
        List<string> findings)
    {
        var waivers = new List<RegressionWaiver>();

        if (!TryChild(root, "waivers", out YamlNode? node))
        {
            findings.Add(Finding("declares no 'waivers'"));
            return waivers;
        }

        // An explicit `waivers: []` is the committed state. A `waivers:` with nothing after it is
        // YAML's null, which says "this field was not filled in" — a different claim, and refused.
        if (node is not YamlSequenceNode sequence)
        {
            findings.Add(Finding("has a 'waivers' that is not a sequence (an empty list writes 'waivers: []')"));
            return waivers;
        }

        var claimed = new HashSet<string>(StringComparer.Ordinal);
        int position = 0;
        foreach (YamlNode item in sequence)
        {
            position++;
            string at = "waivers[" + position.ToString(CultureInfo.InvariantCulture) + "]";

            if (item is not YamlMappingNode waiver)
            {
                findings.Add(Finding("has a non-mapping " + at));
                continue;
            }

            Undeclared(waiver, EntryFields, at + ".", findings);

            string? id = Scalar(waiver, "id");
            if (id is null || !CorpusValidator.IsWellFormedId(id))
            {
                findings.Add(Finding(
                    "has an " + at + " whose 'id' is not a corpus id of the form PUB-0000"));
                continue;
            }

            string? profile = Scalar(waiver, "profile");
            if (profile is null || !profiles.Contains(profile, StringComparer.Ordinal))
            {
                findings.Add(Finding(
                    "has an " + at + " whose 'profile' is '" + (profile ?? "<absent>") + "', not one"
                        + " of the pinned " + string.Join(" | ", profiles)
                        + " (FS-13 §2.5); a waiver covers one profile and the other is another row"));
                continue;
            }

            if (!claimed.Add(id + " " + profile))
            {
                findings.Add(Finding("waives " + id + " under " + profile + " twice"));
                continue;
            }

            string? rationale = Scalar(waiver, "rationale");
            if (string.IsNullOrWhiteSpace(rationale))
            {
                findings.Add(Finding(
                    "has an " + at + " with no 'rationale'; FS-13 §4.2 rule 3 requires a written one"));
                continue;
            }

            IReadOnlyList<string>? approvers = ReadApprovers(waiver, at, findings);
            if (approvers is null)
            {
                continue;
            }

            DateOnly? expiry = ReadExpiry(waiver, at, findings);
            if (expiry is null)
            {
                continue;
            }

            waivers.Add(new RegressionWaiver(id, profile, rationale.Trim(), approvers, expiry.Value));
        }

        return waivers;
    }

    private static List<string>? ReadApprovers(
        YamlMappingNode waiver,
        string at,
        List<string> findings)
    {
        if (!TryChild(waiver, "approvers", out YamlNode? node) || node is not YamlSequenceNode sequence)
        {
            findings.Add(Finding(
                "has an " + at + " whose 'approvers' is not a sequence of maintainer names"));
            return null;
        }

        var names = new List<string>();
        foreach (YamlNode item in sequence)
        {
            string? name = Text(item);
            if (string.IsNullOrWhiteSpace(name))
            {
                findings.Add(Finding("has an " + at + " with an empty entry in 'approvers'"));
                return null;
            }

            names.Add(name.Trim());
        }

        if (names.Distinct(StringComparer.Ordinal).Count() < MinimumApprovers)
        {
            findings.Add(Finding(
                "has an " + at + " signed by "
                    + names.Distinct(StringComparer.Ordinal).Count().ToString(CultureInfo.InvariantCulture)
                    + " distinct maintainer(s); FS-13 §4.2 rule 3 requires "
                    + MinimumApprovers.ToString(CultureInfo.InvariantCulture)));
            return null;
        }

        return names;
    }

    private static DateOnly? ReadExpiry(YamlMappingNode waiver, string at, List<string> findings)
    {
        string? token = Scalar(waiver, "expiry");
        if (token is null)
        {
            findings.Add(Finding(
                "has an " + at + " with no 'expiry'; FS-13 §4.2 rule 3 requires an expiry date and"
                    + " a waiver without one would never fail the run again"));
            return null;
        }

        if (!DateOnly.TryParseExact(token, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly expiry))
        {
            findings.Add(Finding(
                "has an " + at + " whose 'expiry' is '" + token + "', not a yyyy-MM-dd date"));
            return null;
        }

        return expiry;
    }

    private static void Undeclared(
        YamlMappingNode mapping,
        string[] declared,
        string prefix,
        List<string> findings)
    {
        foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping)
        {
            string? key = Text(pair.Key);
            if (key is not null && !declared.Contains(key, StringComparer.Ordinal))
            {
                findings.Add(Finding(
                    "declares '" + prefix + key + "', which is not one of " + string.Join(", ", declared)));
            }
        }
    }

    private static string? Scalar(YamlMappingNode mapping, string key) =>
        TryChild(mapping, key, out YamlNode? node) ? Text(node) : null;

    private static bool TryChild(YamlMappingNode mapping, string key, out YamlNode? node)
    {
        foreach (KeyValuePair<YamlNode, YamlNode> pair in mapping)
        {
            if (string.Equals(Text(pair.Key), key, StringComparison.Ordinal))
            {
                node = pair.Value;
                return true;
            }
        }

        node = null;
        return false;
    }

    private static string? Text(YamlNode? node)
    {
        if (node is not YamlScalarNode scalar)
        {
            return null;
        }

        if (scalar.Style != ScalarStyle.Plain)
        {
            return string.IsNullOrEmpty(scalar.Value) ? null : scalar.Value;
        }

        return NullTokens.Contains(scalar.Value, StringComparer.Ordinal) ? null : scalar.Value;
    }
}
