using System.Globalization;
using Rendlio.Harness.Pipeline;
using Rendlio.Tools.GenFeatures;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Rendlio.Harness.Cli;

/// <summary>
/// The one oracle build a run scores against — FS-13 §2.3.
/// </summary>
/// <param name="Build">Excel build number, e.g. <c>16.0.19029.20144</c>, or null while unpinned.</param>
/// <param name="Channel">Channel code, e.g. <c>MEC</c> for Monthly Enterprise Channel, or null.</param>
/// <param name="ReviewRef">
/// The <c>docs/ops/rebaseline-log.md</c> entry that reviewed this build (FS-13 §2.4 step 5), or null
/// while unpinned. <see cref="RebaselineLog.Authorise"/> resolves it; a pinned build that cites
/// nothing, or cites an entry that reviewed another build or rejected this one, is a configuration
/// error and stops every verb.
/// </param>
/// <param name="Machine">
/// The name every sidecar carries for the machine that exported it, or null to carry the computer's
/// own. An export of a public workbook may be published, and a computer's network name is not
/// something a published file has to say.
/// </param>
/// <remarks>
/// The first three are nullable because a repository may legitimately have no rig; this one had none until
/// 2026-11-27, when RE-1143 registered the operator's own machine and set all three together —
/// <c>spec/harness-config.yaml</c> pins build <c>16.0.20326.20144</c>, channel <c>CC</c> and review
/// reference <c>RB-0002</c> of <c>docs/ops/rebaseline-log.md</c>. §2.1 sets the first two at rig
/// registration and §2.4 step 5 moves them only after a reviewed re-baseline — which is not
/// hypothetical: the commissioning pin was <c>16.0.20326.20132</c> / <c>RB-0001</c>, and Current
/// Channel moved the rig off it four days later, so all three moved together on 2026-12-03
/// (RE-1341) and none of them could have moved alone. While they were null they stayed null
/// deliberately: writing FS-13 §2.3's worked example into the file as though it were the pin would
/// have made a fabricated build number look like a measurement — and §2.3 makes scoring against an
/// unpinned build HRN003, which is exactly the failure a plausible wrong value would hide. That
/// argument is why the null shape is still modelled rather than removed.
/// </remarks>
internal sealed record OraclePin(
    string? Build,
    string? Channel,
    string? ReviewRef = null,
    string? Machine = null)
{
    /// <summary>Whether a build has been pinned at all.</summary>
    internal bool IsPinned => Build is not null && Channel is not null;

    /// <summary>The pinned baseline, or null while unpinned.</summary>
    internal OracleBaseline? Baseline => IsPinned ? new OracleBaseline(Build!, Channel!) : null;

    /// <summary>
    /// The <c>&lt;build&gt;-&lt;channelCode&gt;</c> directory of §2.3, or null while unpinned.
    /// </summary>
    internal string? BaselineDirectory => Baseline?.Directory;
}

/// <summary>The working directories of FS-13 §1.2, relative to the repo root unless rooted.</summary>
/// <param name="Corpus">Local mirror of the blob containers; holds <c>public/</c> and <c>confidential/</c>.</param>
/// <param name="Oracle">Oracle PDFs, keyed by <see cref="OraclePin.BaselineDirectory"/>.</param>
/// <param name="Runs">Candidate renders and scores, per engine version.</param>
/// <param name="Fonts">
/// Root of the materialised candidate font profiles (§2.5): <c>&lt;fonts&gt;/&lt;profile&gt;/</c> is
/// what a candidate render is given as <c>--fonts-dir</c>. Git-ignored like the three above, and
/// for the same kind of reason — one half is Microsoft's fonts, the other is ~51 MB of OFL binaries
/// — so what the repo carries is <c>spec/font-profiles/&lt;profile&gt;/fonts.lock.json</c> and what
/// a run uses is a directory verified against it.
/// </param>
internal sealed record HarnessPaths(string Corpus, string Oracle, string Runs, string Fonts);

/// <summary>
/// The registered confidential runner — FS-13 §1.6, as amended 2026-11-28 (RE-1274), and the
/// sign-off recorded in <c>docs/CORPUS-INTAKE.md</c>.
/// </summary>
/// <param name="Machine">
/// The machine that IS the confidential store, by name. Compared to this machine's own name, once,
/// at dispatch; see <see cref="ConfidentialRunnerMode"/> for why that comparison is case-insensitive
/// and why it is the only machine fact this tool reads.
/// </param>
/// <param name="Store">
/// Absolute path of the store on that machine. It lives OUTSIDE every checkout on purpose: worktrees
/// are created and removed under automation, so a confidential mirror inside one would be deleted
/// with it, and §1.6's KILL clause needs one known location to delete from.
/// </param>
/// <remarks>
/// <para><strong>Optional, and its absence is the whole of the old behaviour.</strong> A config with
/// no <c>confidentialRunner</c> block has no registered machine, so every run it configures is a
/// public one and the isolation guard is unconditional — which is what every run was before this
/// block existed.</para>
/// <para><strong>No secret lives here either.</strong> A machine name and a directory are not
/// credentials: there is no container, no SAS token and no managed identity behind this store, which
/// is precisely what <c>docs/CORPUS-INTAKE.md</c> §5 records as still open.</para>
/// </remarks>
internal sealed record ConfidentialRunnerPin(string Machine, string Store);

/// <summary>
/// Which version of <c>docs/RUBRIC.md</c> a run is entitled to score against, and whether it has
/// been signed yet.
/// </summary>
/// <param name="Version">The rubric version, matching the header of <c>docs/RUBRIC.md</c>.</param>
/// <param name="SignedDate">
/// The date RUBRIC §12 was signed, or null while it is not.
/// </param>
/// <remarks>
/// The rubric is signed BEFORE any fidelity result exists precisely so it cannot be adjusted to fit
/// one, so no scoring output may exist while this is null — the check belongs to the verb that emits
/// scores, and this is the slot it reads. The committed file records 2026-11-27 (RE-1144); nulling
/// it again re-arms the refusal, which is the whole of how the decision is reversed.
/// </remarks>
internal sealed record RubricAttestation(string Version, DateOnly? SignedDate)
{
    /// <summary>Whether RUBRIC §12's signature is on record.</summary>
    internal bool IsSigned => SignedDate is not null;
}

/// <summary>
/// <c>spec/harness-config.yaml</c> — everything a harness run is pinned to that is not a corpus
/// file: the oracle build, the candidate font profiles, the §1.2 paths, the reference date candidate
/// renders are anchored to, and the rubric attestation.
/// </summary>
/// <param name="Version">Schema version of the file. <c>1</c>.</param>
/// <param name="Oracle">The §2.3 pin.</param>
/// <param name="FontProfiles">The §2.5 candidate profiles this rig runs, in run order.</param>
/// <param name="Paths">The §1.2 working directories.</param>
/// <param name="ReferenceDate">
/// The <c>--reference-date</c> every candidate render is given (FS-10, FS-04 §5.7). Pinned in the
/// file rather than defaulted in code: this project must contain no clock, and a corpus scored
/// against "today" would drift its own time-period conditional formatting overnight.
/// </param>
/// <param name="Release">
/// RUBRIC §8's "release under test", as a milestone token from <c>spec/features.yaml</c>'s
/// vocabulary — the boundary <em>O(f)</em> is selected by, and with it which tags a file's compat
/// report has to have flagged.
/// </param>
/// <param name="Rubric">The rubric version and its signature state.</param>
/// <param name="ConfidentialRunner">
/// The registered confidential store (FS-13 §1.6), or null when the file declares none — in which
/// case every run this config drives is a public one.
/// </param>
internal sealed record HarnessConfig(
    int Version,
    OraclePin Oracle,
    IReadOnlyList<string> FontProfiles,
    HarnessPaths Paths,
    DateOnly ReferenceDate,
    string Release,
    RubricAttestation Rubric,
    ConfidentialRunnerPin? ConfidentialRunner = null);

/// <summary>
/// Reads <c>spec/harness-config.yaml</c>.
/// </summary>
/// <remarks>
/// <para>A config problem is an <em>infrastructure</em> error, not a gate failure: the corpus has
/// said nothing yet. So this returns findings that <see cref="Program"/> turns into exit code 2,
/// separately from the HRN diagnostics a corpus produces.</para>
/// <para>Same reader discipline as the sidecars — YamlDotNet's representation model, undeclared keys
/// rejected. A config is the one file where a typo is silent by construction: every field here is a
/// pin, and a pin nothing reads is a pin nobody moved.</para>
/// <para><strong>No secret ever lives here.</strong> Not a storage key, not a SAS token, not a
/// connection string. The corpus containers are reached with the workflow's federated OIDC identity
/// (see <c>.github/workflows/corpus-nightly.yml</c>), and this file is committed.</para>
/// <para><strong><see cref="Load"/> checks one thing <see cref="Read"/> cannot.</strong> FS-13 §2.4
/// step 5's pin-move guard resolves <c>oracle.reviewRef</c> against
/// <c>docs/ops/rebaseline-log.md</c>, which is a second document and therefore needs a repo rather
/// than a string. Everything else is the same reader, so a suite can drive the file's own rules
/// without a checkout.</para>
/// </remarks>
internal static class HarnessConfigReader
{
    /// <summary>The only schema version this reader understands.</summary>
    internal const int SupportedVersion = 1;

    /// <summary>
    /// The environment variable that names a directory holding <c>corpus/</c>, <c>oracle/</c> and
    /// <c>fonts/</c> outside the checkout, so that several checkouts on one computer measure against
    /// the same files. Unset, every path is the config's own.
    /// </summary>
    internal const string DataVariable = "RENDLIO_HARNESS_DATA";

    /// <summary>The keys the file declares, in the order they are written.</summary>
    internal static readonly string[] TopLevelFields =
    [
        "version",
        "oracle",
        "fontProfiles",
        "paths",
        "referenceDate",
        "release",
        "rubric",
        "confidentialRunner",
    ];

    /// <summary>
    /// The milestone tokens that can name a release under test — <c>spec/features.yaml</c>'s
    /// vocabulary in FS-00 §7's order, less <c>OUT</c>.
    /// </summary>
    /// <remarks>
    /// Taken from the registry's own loader rather than restated, for the reason
    /// <see cref="FeatureRegistry"/> gives: a second opinion about which tokens exist would be a
    /// second parser of that file. <c>OUT</c> is dropped because it names content that is out of
    /// scope forever and no release is ever "OUT" — RUBRIC §8 puts it beyond every release, which a
    /// release equal to it could not be.
    /// </remarks>
    internal static readonly IReadOnlyList<string> KnownReleases =
    [
        .. RegistryAreas.Milestones.Where(static token =>
            !string.Equals(token, HonestFlagging.OutOfScopeForever, StringComparison.Ordinal)),
    ];

    /// <summary>The keys under <c>oracle:</c>.</summary>
    internal static readonly string[] OracleFields = ["build", "channel", "reviewRef", "machine"];

    /// <summary>The keys under <c>paths:</c>.</summary>
    internal static readonly string[] PathFields = ["corpus", "oracle", "runs", "fonts"];

    /// <summary>The keys under <c>rubric:</c>.</summary>
    internal static readonly string[] RubricFields = ["version", "signedDate"];

    /// <summary>The keys under <c>confidentialRunner:</c> — FS-13 §1.6.</summary>
    internal static readonly string[] ConfidentialRunnerFields = ["machine", "store"];

    /// <summary>
    /// The candidate font profiles FS-13 §2.5 defines. A config naming anything else is a config
    /// error: a third profile is an FS-13 §2.5 amendment, and a misspelled one silently scores
    /// nothing.
    /// </summary>
    internal static readonly string[] KnownFontProfiles = ["ms-fonts", "ofl-only"];

    private static readonly string[] NullTokens = ["", "~", "null", "Null", "NULL"];

    /// <summary>The outcome of one read: a config, or the reasons there is not one.</summary>
    /// <param name="Config">The configuration, or null.</param>
    /// <param name="Findings">One line per problem, each already naming the file.</param>
    internal sealed record Result(HarnessConfig? Config, IReadOnlyList<string> Findings);

    /// <summary>Reads the configuration from the repo.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The configuration, or the reasons it could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string path = RepoLocator.Absolute(repoRoot, RepoLocator.ConfigRelativePath);
        if (!File.Exists(path))
        {
            return Failed("is missing");
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException ex)
        {
            return Failed("cannot be read — " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Failed("cannot be read — " + ex.Message);
        }

        Result read = Read(text);
        if (read.Config is not { } config)
        {
            return read;
        }

        // FS-13 §2.4 step 5's pin-move guard, and it is here rather than in one verb because a pin
        // nobody reviewed must not be usable by any of them: the tree it names is what `score`
        // measures against, what `oracle-export` exports into, and what the scoreboard records
        // beside every published number. Read cannot do it — it is handed text and the log is a
        // second document — which is the only reason this is two calls and not one.
        IReadOnlyList<string> unauthorised = RebaselineLog.Authorise(repoRoot, config.Oracle);
        if (unauthorised.Count > 0)
        {
            return new Result(null, unauthorised);
        }

        string? data = Environment.GetEnvironmentVariable(DataVariable);
        return string.IsNullOrWhiteSpace(data)
            ? read
            : new Result(config with { Paths = Beneath(config.Paths, data) }, read.Findings);
    }

    /// <summary>Reads the configuration from its text. Exposed so the tests can drive it directly.</summary>
    /// <param name="yaml">The file's text.</param>
    /// <returns>The configuration, or the reasons it could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml"/> is null.</exception>
    internal static Result Read(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);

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

        int? version = ReadVersion(root, findings);
        OraclePin oracle = ReadOracle(root, findings);
        IReadOnlyList<string> profiles = ReadFontProfiles(root, findings);
        HarnessPaths? paths = ReadPaths(root, findings);
        DateOnly? referenceDate = ReadDate(root, "referenceDate", required: true, findings);
        string? release = ReadRelease(root, findings);
        RubricAttestation? rubric = ReadRubric(root, findings);
        ConfidentialRunnerPin? confidentialRunner = ReadConfidentialRunner(root, findings);

        if (findings.Count > 0
            || version is null
            || paths is null
            || referenceDate is null
            || release is null
            || rubric is null)
        {
            return new Result(
                null,
                findings.Count > 0 ? findings : [Finding("is not a complete configuration")]);
        }

        return new Result(
            new HarnessConfig(
                version.Value,
                oracle,
                profiles,
                paths,
                referenceDate.Value,
                release,
                rubric,
                confidentialRunner),
            []);
    }

    /// <summary>
    /// Puts the three trees a checkout only reads (the workbooks, Excel's PDFs and the fonts) under
    /// one directory outside it. The runs stay where the config puts them: they belong to the build
    /// this checkout made.
    /// </summary>
    /// <param name="paths">The configured paths.</param>
    /// <param name="data">The directory <see cref="DataVariable"/> names.</param>
    /// <returns>The paths, with every relative one of the three under <paramref name="data"/>.</returns>
    internal static HarnessPaths Beneath(HarnessPaths paths, string data)
    {
        string root = Path.GetFullPath(data);
        return paths with
        {
            Corpus = Path.Combine(root, paths.Corpus),
            Oracle = Path.Combine(root, paths.Oracle),
            Fonts = Path.Combine(root, paths.Fonts),
        };
    }

    private static Result Failed(string reason) => new(null, [Finding(reason)]);

    private static string Finding(string reason) => RepoLocator.ConfigRelativePath + " " + reason;

    private static int? ReadVersion(YamlMappingNode root, List<string> findings)
    {
        string? token = Scalar(root, "version");
        if (token is null)
        {
            findings.Add(Finding("declares no 'version'"));
            return null;
        }

        if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int version))
        {
            findings.Add(Finding("has a non-numeric 'version' ('" + token + "')"));
            return null;
        }

        if (version != SupportedVersion)
        {
            findings.Add(Finding(
                "declares version " + version.ToString(CultureInfo.InvariantCulture)
                    + "; this harness reads version " + SupportedVersion.ToString(CultureInfo.InvariantCulture)));
            return null;
        }

        return version;
    }

    private static OraclePin ReadOracle(YamlMappingNode root, List<string> findings)
    {
        if (!TryChild(root, "oracle", out YamlNode? node))
        {
            findings.Add(Finding("declares no 'oracle' block"));
            return new OraclePin(null, null);
        }

        if (node is not YamlMappingNode mapping)
        {
            findings.Add(Finding("has an 'oracle' that is not a mapping"));
            return new OraclePin(null, null);
        }

        Undeclared(mapping, OracleFields, "oracle.", findings);

        string? build = Scalar(mapping, "build");
        string? channel = Scalar(mapping, "channel");
        string? reviewRef = Scalar(mapping, "reviewRef");

        // Half a pin is worse than none: a build with no channel names a directory §2.3 cannot
        // spell, and a channel with no build is a claim about a rig nobody registered.
        if ((build is null) != (channel is null))
        {
            findings.Add(Finding(
                "pins only half the oracle: build '" + (build ?? "null") + "', channel '"
                    + (channel ?? "null") + "'. FS-13 §2.3 keys a baseline on both."));
        }

        // And each half has a shape, checked here rather than where a directory is first spelled.
        // §2.3's tree is `<build>-<channelCode>`, so a build carrying a dash or a channel carrying a
        // dot produces a name that cannot be read back as the pin that wrote it — and the reader is
        // where a pin nobody can act on has to fail, not the one verb that happens to act on it.
        if (build is not null && !OracleBaseline.IsBuild(build))
        {
            findings.Add(Finding(
                "pins oracle.build '" + build + "', which is not a build number — FS-13 §2.3 writes"
                    + " them as dot-separated digits, e.g. 16.0.19029.20144."));
        }

        if (channel is not null && !OracleBaseline.IsChannel(channel))
        {
            findings.Add(Finding(
                "pins oracle.channel '" + channel + "', which is not a channel code — FS-13 §2.3"
                    + " writes them as letters and digits, e.g. MEC."));
        }

        // The shape only. Whether the entry exists, reviewed THIS build and accepted it is
        // RebaselineLog.Authorise's, because it needs the repo and this reader is given only text.
        if (reviewRef is not null && !RebaselineLog.IsEntryId(reviewRef))
        {
            findings.Add(Finding(
                "pins oracle.reviewRef '" + reviewRef + "', which is not a " + RebaselineLog.RelativePath
                    + " entry id — they are written " + RebaselineLog.IdPrefix + "nnnn, e.g. "
                    + RebaselineLog.IdPrefix + "0001."));
        }

        return new OraclePin(build, channel, reviewRef, Scalar(mapping, "machine"));
    }

    private static List<string> ReadFontProfiles(YamlMappingNode root, List<string> findings)
    {
        // Counted from here, not from zero: `findings` is the whole file's list and already carries
        // whatever the blocks read before this one added, so "no font profile survived" would
        // otherwise go unsaid on any file that also has an unrelated problem.
        int before = findings.Count;

        if (!TryChild(root, "fontProfiles", out YamlNode? node))
        {
            findings.Add(Finding("declares no 'fontProfiles'"));
            return [];
        }

        if (node is not YamlSequenceNode sequence)
        {
            findings.Add(Finding("has a 'fontProfiles' that is not a sequence"));
            return [];
        }

        var profiles = new List<string>();
        foreach (YamlNode entry in sequence)
        {
            string? profile = Text(entry);
            if (profile is null)
            {
                findings.Add(Finding("has an empty entry in 'fontProfiles'"));
                continue;
            }

            if (!KnownFontProfiles.Contains(profile, StringComparer.Ordinal))
            {
                findings.Add(Finding(
                    "names font profile '" + profile + "', which FS-13 §2.5 does not define (expected "
                        + string.Join(", ", KnownFontProfiles) + ")"));
                continue;
            }

            if (profiles.Contains(profile, StringComparer.Ordinal))
            {
                findings.Add(Finding("names font profile '" + profile + "' twice"));
                continue;
            }

            profiles.Add(profile);
        }

        if (profiles.Count == 0 && findings.Count == before)
        {
            findings.Add(Finding("names no font profile, so a run would score nothing"));
        }

        return profiles;
    }

    private static HarnessPaths? ReadPaths(YamlMappingNode root, List<string> findings)
    {
        if (!TryChild(root, "paths", out YamlNode? node))
        {
            findings.Add(Finding("declares no 'paths' block"));
            return null;
        }

        if (node is not YamlMappingNode mapping)
        {
            findings.Add(Finding("has a 'paths' that is not a mapping"));
            return null;
        }

        Undeclared(mapping, PathFields, "paths.", findings);

        string? corpus = Scalar(mapping, "corpus");
        string? oracle = Scalar(mapping, "oracle");
        string? runs = Scalar(mapping, "runs");
        string? fonts = Scalar(mapping, "fonts");

        foreach ((string field, string? value) in new[]
        {
            ("paths.corpus", corpus),
            ("paths.oracle", oracle),
            ("paths.runs", runs),
            ("paths.fonts", fonts),
        })
        {
            if (value is null)
            {
                findings.Add(Finding("declares no '" + field + "'"));
            }
        }

        return corpus is null || oracle is null || runs is null || fonts is null
            ? null
            : new HarnessPaths(corpus, oracle, runs, fonts);
    }

    /// <summary>Reads <c>release</c> — RUBRIC §8's release under test.</summary>
    /// <param name="root">The file's root mapping.</param>
    /// <param name="findings">Where a problem is recorded.</param>
    /// <returns>The milestone token, or null.</returns>
    /// <remarks>
    /// Required and validated against the registry's vocabulary, because every value it can take is
    /// a different corpus verdict: the token decides which of a file's tags are in <em>O(f)</em>,
    /// and a token no registry entry uses would put <em>every</em> tag beyond the release and fail
    /// a whole corpus on RUBRIC §8. A default in code would be the same value with nobody's name on
    /// it — and this file's own header is that every value in it is a pin whose movement is a
    /// reviewed procedure.
    /// </remarks>
    private static string? ReadRelease(YamlMappingNode root, List<string> findings)
    {
        string? token = Scalar(root, "release");
        if (token is null)
        {
            findings.Add(Finding(
                "declares no 'release'. RUBRIC §8 tests every tag whose milestone is beyond the"
                    + " release under test, so a run without one has no boundary to test against."));
            return null;
        }

        if (!KnownReleases.Contains(token, StringComparer.Ordinal))
        {
            findings.Add(Finding(
                "names release '" + token + "', which is not a milestone spec/features.yaml uses"
                    + " (expected " + string.Join(", ", KnownReleases) + ")"));
            return null;
        }

        return token;
    }

    private static RubricAttestation? ReadRubric(YamlMappingNode root, List<string> findings)
    {
        if (!TryChild(root, "rubric", out YamlNode? node))
        {
            findings.Add(Finding("declares no 'rubric' block"));
            return null;
        }

        if (node is not YamlMappingNode mapping)
        {
            findings.Add(Finding("has a 'rubric' that is not a mapping"));
            return null;
        }

        Undeclared(mapping, RubricFields, "rubric.", findings);

        string? version = Scalar(mapping, "version");
        if (version is null)
        {
            findings.Add(Finding("declares no 'rubric.version'"));
        }

        DateOnly? signedDate = ReadDate(mapping, "signedDate", required: false, findings);

        return version is null ? null : new RubricAttestation(version, signedDate);
    }

    /// <summary>Reads the optional <c>confidentialRunner</c> block — FS-13 §1.6.</summary>
    /// <param name="root">The file's root mapping.</param>
    /// <param name="findings">Where a problem is recorded.</param>
    /// <returns>The pin, or null when the block is absent or in error.</returns>
    /// <remarks>
    /// <para><strong>Optional, unlike every other block here.</strong> Absent means "no machine is
    /// the confidential store", which is a statement a repository is entitled to make and was the
    /// only one it could make before RE-1274. Present-but-broken is not the same thing and is a
    /// finding: a half-written pin would put the store nowhere while reading as though it were
    /// somewhere.</para>
    /// <para><strong><c>store</c> is checked for SHAPE here and for existence nowhere near here.</strong>
    /// This reader runs on Linux CI over a committed file that pins a Windows path, so
    /// <c>Directory.Exists</c> is guaranteed false there and would refuse the config on one platform
    /// only. Even <em>rootedness</em> cannot be asked of <see cref="Path.IsPathRooted(string)"/>,
    /// which answers <see langword="false"/> for <c>C:/rendlio-store</c> on Linux — so it is decided
    /// from the characters by <see cref="RepoLocator.LooksRooted"/>, the same reader
    /// <c>OPEN-11</c>'s containment rule uses and for the same stated reason
    /// (<c>docs/DEVELOPMENT.md</c> §6 checklist row 2). Whether the directory is <em>there</em> is
    /// asked once, on the machine the pin names, by <see cref="ConfidentialRunnerMode.Resolve"/>.</para>
    /// </remarks>
    private static ConfidentialRunnerPin? ReadConfidentialRunner(
        YamlMappingNode root,
        List<string> findings)
    {
        if (!TryChild(root, "confidentialRunner", out YamlNode? node))
        {
            return null;
        }

        if (node is not YamlMappingNode mapping)
        {
            findings.Add(Finding("has a 'confidentialRunner' that is not a mapping"));
            return null;
        }

        Undeclared(mapping, ConfidentialRunnerFields, "confidentialRunner.", findings);

        string? machine = Scalar(mapping, "machine");
        string? store = Scalar(mapping, "store");

        if (machine is null)
        {
            findings.Add(Finding(
                "declares a 'confidentialRunner' with no 'machine'. FS-13 §1.6's store is a"
                    + " registered machine, and a block that names none registers nothing."));
        }

        bool rooted = store is not null && RepoLocator.LooksRooted(store);

        if (store is null)
        {
            findings.Add(Finding(
                "declares a 'confidentialRunner' with no 'store'. The store root is the one pin"
                    + " every confidential tree hangs off (FS-13 §1.2)."));
        }
        else if (!rooted)
        {
            // Rooted and not repo-relative, which is the opposite of `paths.*` above — and the
            // difference is the point. A store inside a checkout is removed with the checkout, and
            // §1.6's KILL clause would then have nothing to delete from.
            findings.Add(Finding(
                "pins confidentialRunner.store '" + store + "', which is not a rooted path. The"
                    + " confidential store lives outside every checkout (FS-13 §1.6), so it is named"
                    + " absolutely rather than relative to this repo."));
        }

        return machine is null || store is null || !rooted
            ? null
            : new ConfidentialRunnerPin(machine, store);
    }

    private static DateOnly? ReadDate(
        YamlMappingNode mapping,
        string field,
        bool required,
        List<string> findings)
    {
        string? token = Scalar(mapping, field);
        if (token is null)
        {
            if (required)
            {
                findings.Add(Finding("declares no '" + field + "'"));
            }

            return null;
        }

        if (DateOnly.TryParseExact(
                token,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly value))
        {
            return value;
        }

        findings.Add(Finding("has a '" + field + "' of '" + token + "', not an ISO yyyy-MM-dd date"));
        return null;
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
