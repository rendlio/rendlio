using System.Globalization;

namespace Rendlio.Harness.Cli;

/// <summary>
/// One row of <c>docs/ops/rebaseline-log.md</c>'s entry table — a review that happened, and what it
/// concluded (FS-13 §2.4 steps 4-5).
/// </summary>
/// <param name="Id">The entry id, which is what <c>oracle.reviewRef</c> names.</param>
/// <param name="Date">The date the review concluded, ISO.</param>
/// <param name="FromBuild">
/// The baseline the pin left, or null for the commissioning row — the first pin a rig ever has,
/// which supersedes nothing.
/// </param>
/// <param name="ToBuild">The baseline the pin moved to, <c>&lt;build&gt;-&lt;channelCode&gt;</c>.</param>
/// <param name="FilesReviewed">How many files the review looked at — HRN011's <c>{n}</c>.</param>
/// <param name="Outcome">
/// <see cref="RebaselineLog.Accepted"/> or <see cref="RebaselineLog.Rejected"/>: whether the review
/// accepted the new baseline (FS-13 §2.4 step 4 (a)) or found a rig fault (step 4 (b)).
/// </param>
/// <param name="Reviewers">Who reviewed it. Names, as the ops record writes them.</param>
/// <param name="Tracker">The tracker key the re-baseline was carried out under.</param>
internal sealed record RebaselineLogEntry(
    string Id,
    DateOnly Date,
    OracleBaseline? FromBuild,
    OracleBaseline ToBuild,
    int FilesReviewed,
    string Outcome,
    string Reviewers,
    string Tracker)
{
    /// <summary>Whether this entry is a completed review that accepted its new baseline.</summary>
    /// <remarks>
    /// A rejected review is a completed review too — it concluded that the rig was at fault and the
    /// corpus must be re-exported (FS-13 §2.4 step 4 (b)) — but step 5 moves the pin only after a
    /// review, and a review whose answer was "the new tree is wrong" is not one the pin may cite.
    /// </remarks>
    internal bool AuthorisesPin =>
        string.Equals(Outcome, RebaselineLog.Accepted, StringComparison.Ordinal);
}

/// <summary>
/// <c>docs/ops/rebaseline-log.md</c> — the record FS-13 §2.4 step 4 asks reviewers to write, and
/// the thing <c>spec/harness-config.yaml</c>'s <c>oracle.reviewRef</c> points at.
/// </summary>
/// <remarks>
/// <para><strong>Why the harness reads an ops document at all.</strong> FS-13 §2.4 step 5 is one
/// sentence — "Only after review does the harness config pin move to the new build" — and a rule of
/// that shape is worthless as an instruction, for the reason
/// <see cref="Rendlio.Harness.Pipeline.RubricSignatureGate"/> gives about RUBRIC §12: the move that
/// breaks it is the move nobody remembered was forbidden. The only way to make it mechanical from
/// the harness side is to require the pin to cite a review record and to resolve the citation. So
/// the log is a document a person writes and a machine reads, and the shape below is the part of it
/// that has to be parseable.</para>
/// <para><strong>Every pin is named by an entry, including the first.</strong> §2.4 step 5 is about
/// a <em>move</em>, and a config alone cannot know what the previous pin was — nothing in the repo
/// records the pin's history but this file. Requiring the current pin to resolve to an entry is what
/// makes the rule total: to change the pin you must add an entry naming the new build, and adding
/// one is writing the review down. The first pin a rig ever has is not a §2.4 re-baseline, so its
/// entry writes <c>—</c> in the "From build" column and is the rig's commissioning record (§2.1).
/// That row is this reader's requirement rather than the FS's sentence, and it is stated in the log
/// document and in this project's README because of it.</para>
/// <para><strong>Read as text, not through a markdown parser.</strong> The reason
/// <c>HrnTableTests</c> and <c>UsageTests</c> give for FS-13's own tables: a package reference for
/// one table would be an FS-00 §5 decision, and the row shape here is fixed by the document that
/// declares it.</para>
/// </remarks>
internal static class RebaselineLog
{
    /// <summary>The log, as the repo names it.</summary>
    internal const string RelativePath = "docs/ops/rebaseline-log.md";

    /// <summary>The config key an entry id is cited from.</summary>
    internal const string ConfigKey = "oracle.reviewRef";

    /// <summary>FS-13 §2.4 step 4 (a) — the new baseline is Excel's own change, and is accepted.</summary>
    internal const string Accepted = "accepted";

    /// <summary>FS-13 §2.4 step 4 (b) — a rig fault; the tree is re-exported and the pin stays.</summary>
    internal const string Rejected = "rejected";

    /// <summary>The two outcomes an entry may record, in the order §2.4 step 4 lists them.</summary>
    internal static readonly string[] Outcomes = [Accepted, Rejected];

    /// <summary>The heading whose table is the entry list.</summary>
    internal const string EntriesHeading = "## Entries";

    /// <summary>What the "From build" cell holds on a commissioning row.</summary>
    internal const string NoPreviousBuild = "—";

    /// <summary>The shape of an entry id: <c>RB-</c> and four digits.</summary>
    internal const string IdPrefix = "RB-";

    /// <summary>The outcome of one read: the entries, or the reasons there are not any.</summary>
    /// <param name="Entries">The entries in document order, or null when the document does not read.</param>
    /// <param name="Findings">One line per problem, each already naming the file.</param>
    internal sealed record Result(IReadOnlyList<RebaselineLogEntry>? Entries, IReadOnlyList<string> Findings);

    /// <summary>Reads the committed log.</summary>
    /// <param name="repoRoot">Absolute repo root.</param>
    /// <returns>The entries, or the reasons there are not any.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="repoRoot"/> is null.</exception>
    internal static Result Load(string repoRoot)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);

        string path = RepoLocator.Absolute(repoRoot, RelativePath);
        if (!File.Exists(path))
        {
            return Failed("is missing");
        }

        try
        {
            return Read(File.ReadAllText(path));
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

    /// <summary>Reads the log from its text. Exposed so the tests can drive it directly.</summary>
    /// <param name="markdown">The document.</param>
    /// <returns>The entries, or the reasons there are not any.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is null.</exception>
    /// <remarks>
    /// An entry that does not parse is a finding rather than a skipped row. A log with a malformed
    /// row is a log a pin might be citing, and a reader that quietly dropped the row would answer
    /// "no such entry" — which reads as an unreviewed pin and sends the operator to fix the config
    /// rather than the record.
    /// </remarks>
    internal static Result Read(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        var entries = new List<RebaselineLogEntry>();
        var findings = new List<string>();
        bool inSection = false;
        bool sectionSeen = false;

        foreach (string raw in markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            string line = raw.Trim();

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inSection = string.Equals(line, EntriesHeading, StringComparison.Ordinal);
                sectionSeen |= inSection;
                continue;
            }

            if (!inSection || !line.StartsWith("| " + IdPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (Entry(line, findings) is { } entry)
            {
                entries.Add(entry);
            }
        }

        if (!sectionSeen)
        {
            return Failed("has no '" + EntriesHeading + "' heading, so no entry can be cited");
        }

        string[] duplicates =
        [
            .. entries
                .GroupBy(entry => entry.Id, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .Order(StringComparer.Ordinal),
        ];

        foreach (string duplicate in duplicates)
        {
            // Two rows with one id is a citation that resolves to two different reviews, and the
            // reader cannot pick. Refused rather than first-wins: whichever it picked would be the
            // one nobody meant.
            findings.Add(Finding("declares entry '" + duplicate + "' twice"));
        }

        return findings.Count > 0 ? new Result(null, findings) : new Result(entries, []);
    }

    /// <summary>
    /// Whether a pinned oracle build may stand: it cites an entry, and that entry is a completed
    /// review that accepted this build (FS-13 §2.4 step 5).
    /// </summary>
    /// <param name="repoRoot">Absolute repo root — where the log is read from.</param>
    /// <param name="pin">The configuration's oracle block.</param>
    /// <returns>One finding per problem; empty when the pin is authorised, or when there is none.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    /// <remarks>
    /// An unpinned configuration is authorised by having nothing to authorise — the state this
    /// repository was in until RE-1143 registered the rig of FS-13 §2.1 on 2026-11-27, and the state
    /// any consumer starting from a fresh checkout of the harness is in. What that state may not
    /// carry is a review reference — a citation with no pin is a record of a move that did not
    /// happen.
    /// </remarks>
    internal static IReadOnlyList<string> Authorise(string repoRoot, OraclePin pin)
    {
        ArgumentNullException.ThrowIfNull(repoRoot);
        ArgumentNullException.ThrowIfNull(pin);

        if (pin.Baseline is not { } baseline)
        {
            return pin.ReviewRef is null
                ? []
                : [ConfigFinding(
                    "carries " + ConfigKey + " '" + pin.ReviewRef + "' with no oracle build pinned. "
                        + "FS-13 §2.4 step 5 moves the pin after a review; a citation with no pin "
                        + "records a move that did not happen.")];
        }

        if (pin.ReviewRef is not { } reference)
        {
            return [ConfigFinding(
                "pins oracle build " + baseline.Directory + " and carries no " + ConfigKey + ". "
                    + "FS-13 §2.4 step 5: the pin moves only after a review, so every pinned build "
                    + "names the " + RelativePath + " entry that reviewed it.")];
        }

        Result log = Load(repoRoot);
        if (log.Entries is not { } entries)
        {
            return
            [
                ConfigFinding(
                    "pins oracle build " + baseline.Directory + " and cites " + ConfigKey + " '"
                        + reference + "', which cannot be resolved:"),
                .. log.Findings,
            ];
        }

        RebaselineLogEntry? entry = entries.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, reference, StringComparison.Ordinal));

        if (entry is null)
        {
            return [ConfigFinding(
                "cites " + ConfigKey + " '" + reference + "', which " + RelativePath + " does not "
                    + "declare. A pin no review record names is a pin nobody recorded.")];
        }

        if (entry.ToBuild != baseline)
        {
            // The commonest way a pin moves silently: the build is edited and the citation is left
            // pointing at the review of the build before it.
            return [ConfigFinding(
                "pins oracle build " + baseline.Directory + " and cites " + reference + ", which "
                    + "reviewed " + entry.ToBuild.Directory + ". FS-13 §2.4 step 5 moves the pin to "
                    + "the build that was reviewed, and to no other.")];
        }

        return entry.AuthorisesPin
            ? []
            : [ConfigFinding(
                "cites " + reference + ", whose outcome is '" + entry.Outcome + "'. FS-13 §2.4 step "
                    + "4 (b) fixes the rig and re-exports rather than moving the pin, so only an '"
                    + Accepted + "' review authorises a build.")];
    }

    private static RebaselineLogEntry? Entry(string line, List<string> findings)
    {
        string[] cells = [.. line.Split('|').Select(cell => cell.Trim())];

        // A leading and a trailing empty cell come from the row's outer pipes, so eight columns of
        // data are ten fields.
        if (cells.Length != 10)
        {
            findings.Add(Finding(
                "has an entry row with " + (cells.Length - 2).ToString(CultureInfo.InvariantCulture)
                    + " columns, not 8: " + line));
            return null;
        }

        string id = cells[1];
        string reasons = string.Empty;

        if (!IsEntryId(id))
        {
            findings.Add(Finding("has an entry id '" + id + "', which is not " + IdPrefix + "nnnn"));
            return null;
        }

        if (!DateOnly.TryParseExact(
                cells[2],
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly date))
        {
            reasons += " has a date '" + cells[2] + "', not an ISO yyyy-MM-dd date;";
        }

        OracleBaseline? from = null;
        if (!string.Equals(cells[3], NoPreviousBuild, StringComparison.Ordinal)
            && !OracleBaseline.TryParse(cells[3], out from))
        {
            reasons += " has a 'From build' of '" + cells[3] + "', which is neither "
                + NoPreviousBuild + " nor a <build>-<channelCode> (FS-13 §2.3);";
        }

        if (!OracleBaseline.TryParse(cells[4], out OracleBaseline? to))
        {
            reasons += " has a 'To build' of '" + cells[4]
                + "', which is not a <build>-<channelCode> (FS-13 §2.3);";
        }

        if (!int.TryParse(cells[5], NumberStyles.None, CultureInfo.InvariantCulture, out int reviewed))
        {
            reasons += " has a 'Files reviewed' of '" + cells[5] + "', which is not a count;";
        }

        string outcome = cells[6];
        if (!Outcomes.Contains(outcome, StringComparer.Ordinal))
        {
            reasons += " has an outcome '" + outcome + "', which is not one of "
                + string.Join(", ", Outcomes) + ";";
        }

        if (cells[7].Length == 0)
        {
            reasons += " names no reviewer, so nothing says who completed it;";
        }

        if (cells[8].Length == 0)
        {
            reasons += " names no tracker key;";
        }

        if (reasons.Length > 0)
        {
            findings.Add(Finding("entry " + id + reasons.TrimEnd(';')));
            return null;
        }

        return new RebaselineLogEntry(id, date, from, to!, reviewed, outcome, cells[7], cells[8]);
    }

    /// <summary>Whether a token is an entry id: <c>RB-</c> followed by four ASCII digits.</summary>
    /// <param name="id">The candidate.</param>
    /// <returns><see langword="true"/> when it is one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    internal static bool IsEntryId(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        return id.Length == IdPrefix.Length + 4
            && id.StartsWith(IdPrefix, StringComparison.Ordinal)
            && id[IdPrefix.Length..].All(char.IsAsciiDigit);
    }

    private static Result Failed(string reason) => new(null, [Finding(reason)]);

    private static string Finding(string reason) => RelativePath + " " + reason;

    private static string ConfigFinding(string reason) =>
        RepoLocator.ConfigRelativePath + " " + reason;
}
