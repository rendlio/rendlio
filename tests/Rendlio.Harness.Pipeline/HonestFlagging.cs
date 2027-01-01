using System.Globalization;

namespace Rendlio.Harness.Pipeline;

/// <summary>
/// One thing a file's compat report had to say and did not — the subject of an <c>HRN012</c>.
/// </summary>
/// <param name="Subject">
/// What was not reported, in the form the diagnostic's <c>{featureId}</c> slot carries: a feature id
/// for RUBRIC §8's tag arm, and <c>fonts.substitutions[requested=&lt;family&gt;]</c> for its
/// <c>ofl-only</c> clause — the record that is absent, named rather than paraphrased.
/// </param>
/// <param name="Reason">
/// What the report said instead, in one clause: that no entry carries the id, that the entry's
/// status is one RUBRIC §8 excludes, or that its count is zero. Printed under the diagnostic,
/// because FS-13's HRN012 template has no slot for it and "not reported" alone does not tell a
/// reader whether to add an entry or to fix one.
/// </param>
internal sealed record HonestFlaggingMiss(string Subject, string Reason);

/// <summary>RUBRIC §8's verdict on one file, under one FS-13 §2.5 font profile.</summary>
/// <param name="Id">The corpus id, or a fixture id.</param>
/// <param name="Obligations">
/// <em>O(f)</em> — the file's tags whose milestone is beyond the release under test, or OUT —
/// ordinal-ordered and deduplicated. Empty is a real answer: a file every tag of which the release
/// under test commits to is outside RUBRIC §8's corpus-level population.
/// </param>
/// <param name="Misses">Every obligation the report did not meet, in <paramref name="Obligations"/> order.</param>
/// <param name="Evaluated">
/// Whether there was a compat report to test at all. False when the run produced none — a render
/// that crashed, or an adapter with nothing to say — and then <paramref name="Misses"/> is empty
/// because RUBRIC §8's subject ("the compat report produced for <em>f</em>") does not exist, not
/// because the file passed.
/// </param>
internal sealed record HonestFlaggingResult(
    string Id,
    IReadOnlyList<string> Obligations,
    IReadOnlyList<HonestFlaggingMiss> Misses,
    bool Evaluated)
{
    /// <summary>Whether the file met every obligation the report was tested against.</summary>
    internal bool Passed => Misses.Count == 0;

    /// <summary>
    /// Whether this file is one of the "files with non-empty <em>O(f)</em>" RUBRIC §8's corpus-level
    /// requirement counts, and FS-13 §5.2's <c>honestFlagging.files</c> with it.
    /// </summary>
    /// <remarks>
    /// A file whose run produced no report is excluded, and the run says so on stderr rather than
    /// letting the denominator shrink quietly: a denominator that was measured and one that was
    /// never read produce the same percentage and mean opposite things — the rule FS-13 §3 step 4
    /// already states for an empty region set.
    /// </remarks>
    internal bool Counted => Evaluated && Obligations.Count > 0;
}

/// <summary>
/// FS-13 §5.2's <c>honestFlagging{files, pass, pct}</c> for one profile's run.
/// </summary>
/// <param name="Files">Files with a non-empty <em>O(f)</em> that were evaluated.</param>
/// <param name="Pass">How many of them passed RUBRIC §8.</param>
internal sealed record HonestFlaggingAggregate(int Files, int Pass)
{
    /// <summary>An aggregate over no file at all.</summary>
    internal static HonestFlaggingAggregate Empty { get; } = new(0, 0);

    /// <summary>
    /// The percentage RUBRIC §8 requires to be 100, or null when <see cref="Files"/> is zero.
    /// </summary>
    /// <remarks>
    /// Null rather than 100 for an empty denominator: "100 %" there would assert that every file
    /// passed a test no file took, and it is exactly the reading that makes a corpus with no
    /// stretch-tagged file look like a corpus that tells the truth about one.
    /// </remarks>
    internal double? Pct => Files == 0 ? null : 100.0 * Pass / Files;

    /// <summary>Composes the aggregate over one run's per-file results.</summary>
    /// <param name="results">Every file the run evaluated, in run order.</param>
    /// <returns>The aggregate.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="results"/> is null.</exception>
    internal static HonestFlaggingAggregate Of(IReadOnlyList<HonestFlaggingResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        HonestFlaggingResult[] counted = [.. results.Where(static result => result.Counted)];
        return new HonestFlaggingAggregate(counted.Length, counted.Count(static result => result.Passed));
    }
}

/// <summary>
/// RUBRIC §8's honest-flagging test — G1's second criterion, applied to one file at a time.
/// </summary>
/// <remarks>
/// <para><strong>The test, in RUBRIC §8's words.</strong> "For a file <em>f</em> with tag set
/// <em>T(f)</em>, let <em>O(f)</em> = the tags in <em>T(f)</em> whose milestone is beyond the scope
/// of the release under test, or OUT. <em>f</em> passes the honest-flagging test if and only if, for
/// every feature ID <em>t</em> in <em>O(f)</em>, the compat report produced for <em>f</em> contains
/// a <c>features[]</c> entry with <c>id = t</c>, <c>status</c> in {<c>approximated</c>,
/// <c>unsupported</c>, <c>skipped</c>} (never <c>rendered</c>, never absent), and <c>count ≥ 1</c>.
/// In the <c>ofl-only</c> profile, every substituted font must additionally appear in
/// <c>fonts.substitutions</c>." Nothing here interprets that sentence; it implements it.</para>
/// <para><strong>The milestone set is derived, never listed.</strong> <see cref="Beyond"/> takes the
/// registry's own ordered vocabulary and the release under test, so the seven tokens live in
/// <c>spec/features.yaml</c>'s loader and in FS-00 §7, not here. A hard-coded
/// <c>["M1S", "M2", "M4", "M5", "M6", "OUT"]</c> would be right for exactly one release and silently
/// wrong the day <c>release</c> in <c>spec/harness-config.yaml</c> moves — which is the one edit
/// that pin exists to make reviewable.</para>
/// <para><strong>What "the scope of the release under test" means is FS-13 <c>OPEN-29</c>.</strong>
/// RUBRIC defines it for exactly one release: §7.1's "committed M1 scope (every tag's milestone in
/// <c>spec/features.yaml</c> is M1)". The implemented fallback reads FS-00 §7's token order as the
/// progression it is written as — a release's scope is every milestone at or before it, and OUT is
/// never in any release's scope — which reproduces §7.1 exactly at M1 and is corroborated at M4 by
/// FS-13 §1.7's own row ("M1 rule extended to all M1S + M4 feature IDs"). It is a fallback and not a
/// reading of the rubric, so it is recorded on that row rather than asserted here.</para>
/// <para><strong>Both arms are evaluated on every file; only the tag arm's population is
/// counted.</strong> RUBRIC §8's second sentence defines "<em>f</em> passes" without restricting the
/// <c>ofl-only</c> clause to files with a non-empty <em>O(f)</em>; its third scopes the 100 %
/// requirement to those files. Implementing the second narrowly would be narrowing the rubric, so a
/// substitution the report failed to declare is an <c>HRN012</c> on any file — while
/// <see cref="HonestFlaggingAggregate"/> counts the population §8 names and FS-13 §5.2 publishes.
/// The verb prints both numbers so the aggregate can never read as the verdict.</para>
/// </remarks>
internal static class HonestFlagging
{
    /// <summary>
    /// The milestone token for content that is out of scope forever — always beyond every release
    /// (RUBRIC §8's "or OUT").
    /// </summary>
    internal const string OutOfScopeForever = "OUT";

    /// <summary>
    /// The FS-13 §2.5 profile whose run RUBRIC §8 additionally tests for declared substitutions:
    /// the one that mirrors a user without the Microsoft fonts.
    /// </summary>
    /// <remarks>
    /// Spelled here rather than reached for across the seam, because this project references nothing;
    /// <c>HonestFlaggingProfileTests</c> holds it against <c>HarnessConfigReader.KnownFontProfiles</c>
    /// from the one assembly that can see both.
    /// </remarks>
    internal const string SubstitutionProfile = "ofl-only";

    /// <summary>The one id every kind of chart beside the five common ones had until 1 January 2027, and a case's tags may still name.</summary>
    private const string OtherCharts = "F-CHT-other";

    /// <summary>What the kinds under that id are called in a report now, where they are not drawn or not drawn as they are.</summary>
    private static readonly string[] Families =
        ["F-CHT-3d", "F-CHT-bubble", "F-CHT-chartex", "F-CHT-doughnut", "F-CHT-ofpie", "F-CHT-radar", "F-CHT-stock", "F-CHT-surface"];

    /// <summary>
    /// The milestone tokens beyond a release's scope — the set <em>O(f)</em> is selected by.
    /// </summary>
    /// <param name="release">The release under test, from <c>release</c> in <c>spec/harness-config.yaml</c>.</param>
    /// <param name="milestoneOrder">
    /// The registry's milestone vocabulary in FS-00 §7's order, <see cref="OutOfScopeForever"/>
    /// included.
    /// </param>
    /// <returns>Every token beyond <paramref name="release"/>, plus <see cref="OutOfScopeForever"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="release"/> is not one of <paramref name="milestoneOrder"/>, or is
    /// <see cref="OutOfScopeForever"/> — which names no release.
    /// </exception>
    internal static IReadOnlySet<string> Beyond(string release, IReadOnlyList<string> milestoneOrder)
    {
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(milestoneOrder);

        if (string.Equals(release, OutOfScopeForever, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                OutOfScopeForever + " names content that is out of scope forever, not a release.",
                nameof(release));
        }

        int at = -1;
        for (int index = 0; index < milestoneOrder.Count; index++)
        {
            if (string.Equals(milestoneOrder[index], release, StringComparison.Ordinal))
            {
                at = index;
                break;
            }
        }

        if (at < 0)
        {
            throw new ArgumentException(
                "'" + release + "' is not one of the registry's milestones ("
                    + string.Join(", ", milestoneOrder) + ").",
                nameof(release));
        }

        // OUT is added by name rather than by position: it is last in FS-00 §7's list today, so the
        // index test would already catch it, and a vocabulary that ever wrote it elsewhere would
        // silently put out-of-scope-forever content inside a release's scope.
        var beyond = new HashSet<string>(StringComparer.Ordinal) { OutOfScopeForever };
        for (int index = at + 1; index < milestoneOrder.Count; index++)
        {
            beyond.Add(milestoneOrder[index]);
        }

        return beyond;
    }

    /// <summary>
    /// <em>O(f)</em> for one file, and the tags whose milestone could not be looked up.
    /// </summary>
    /// <param name="tags">The sidecar's <c>features</c> list — <em>T(f)</em>.</param>
    /// <param name="milestoneOf">Every registered id paired with its milestone token.</param>
    /// <param name="beyond">The set <see cref="Beyond"/> computed for the release under test.</param>
    /// <returns>
    /// The obligations, ordinal-ordered and deduplicated, and — separately — the tags no registry
    /// entry declares.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// An unregistered tag is returned rather than dropped. Its milestone is unknown, so it can be
    /// neither in <em>O(f)</em> nor out of it, and a run that quietly ignored it would let a typo in
    /// a stretch tag remove a file's whole obligation. FS-13 §1.3 rule 3 already has the code for it
    /// — <c>HRN006</c> — and the caller raises it.
    /// </remarks>
    internal static (IReadOnlyList<string> Obligations, IReadOnlyList<string> UnknownTags) Select(
        IReadOnlyList<string> tags,
        IReadOnlyDictionary<string, string> milestoneOf,
        IReadOnlySet<string> beyond)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(milestoneOf);
        ArgumentNullException.ThrowIfNull(beyond);

        var obligations = new SortedSet<string>(StringComparer.Ordinal);
        var unknown = new SortedSet<string>(StringComparer.Ordinal);

        foreach (string tag in tags)
        {
            if (!milestoneOf.TryGetValue(tag, out string? milestone))
            {
                unknown.Add(tag);
                continue;
            }

            if (beyond.Contains(milestone))
            {
                obligations.Add(tag);
            }
        }

        return ([.. obligations], [.. unknown]);
    }

    /// <summary>
    /// Runs RUBRIC §8 over one file's obligations and the compat report its run produced.
    /// </summary>
    /// <param name="id">The corpus id, or a fixture id.</param>
    /// <param name="obligations"><em>O(f)</em>, from <see cref="Select"/>.</param>
    /// <param name="report">
    /// The report's facts, or null when the run produced none — see
    /// <see cref="HonestFlaggingResult.Evaluated"/>.
    /// </param>
    /// <param name="fontProfile">The FS-13 §2.5 profile the run scored under.</param>
    /// <returns>The verdict.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="report"/> is null.</exception>
    internal static HonestFlaggingResult Evaluate(
        string id,
        IReadOnlyList<string> obligations,
        CompatReportFacts? report,
        string fontProfile)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(obligations);
        ArgumentNullException.ThrowIfNull(fontProfile);

        if (report is null)
        {
            return new HonestFlaggingResult(id, obligations, [], Evaluated: false);
        }

        List<HonestFlaggingMiss> misses = [];
        foreach (string featureId in obligations)
        {
            if (TagMiss(featureId, report) is { } miss)
            {
                misses.Add(miss);
            }
        }

        if (string.Equals(fontProfile, SubstitutionProfile, StringComparison.Ordinal))
        {
            misses.AddRange(SubstitutionMisses(report));
        }

        return new HonestFlaggingResult(id, obligations, misses, Evaluated: true);
    }

    /// <summary>
    /// RUBRIC §8's three conditions on one obligation's <c>features[]</c> entry.
    /// </summary>
    /// <param name="featureId">The obligation.</param>
    /// <param name="report">The report's facts.</param>
    /// <returns>The miss, or null when the report meets the obligation.</returns>
    /// <remarks>
    /// FS-09 §6 lets one id carry several entries ("then by status in the §3 declaration order when
    /// one id carries several"), and §8 asks that the report "contains a <c>features[]</c> entry"
    /// meeting all three conditions — so one qualifying entry is a pass whatever sits beside it, and
    /// the reason quotes what was there when none qualifies. A tag that was written before its feature got several ids is
    /// met by any of them (<see cref="Families"/>).
    /// </remarks>
    private static HonestFlaggingMiss? TagMiss(string featureId, CompatReportFacts report)
    {
        ReportedFeature[] entries =
        [
            .. report.Features.Where(entry => string.Equals(entry.Id, featureId, StringComparison.Ordinal)
                || (featureId == OtherCharts && Families.Contains(entry.Id, StringComparer.Ordinal))),
        ];

        if (entries.Length == 0)
        {
            return new HonestFlaggingMiss(
                featureId,
                "the report carries no features[] entry for it — RUBRIC §8 admits "
                    + string.Join(", ", FeatureStatuses.HonestlyFlagged) + ", never absent");
        }

        if (entries.Any(entry =>
            FeatureStatuses.HonestlyFlagged.Contains(entry.Status, StringComparer.Ordinal)
            && entry.Count >= 1))
        {
            return null;
        }

        return new HonestFlaggingMiss(
            featureId,
            "the report carries " + string.Join(", ", entries.Select(Describe))
                + ", and RUBRIC §8 needs one of " + string.Join(", ", FeatureStatuses.HonestlyFlagged)
                + " with count >= 1");
    }

    /// <summary>
    /// RUBRIC §8's <c>ofl-only</c> clause: every substituted font declared in
    /// <c>fonts.substitutions</c>.
    /// </summary>
    /// <param name="report">The report's facts.</param>
    /// <returns>One miss per undeclared family, in the report's own order.</returns>
    /// <remarks>
    /// <para><strong>The substitutions a reader of the report can establish independently are the
    /// families it lists as missing</strong> — and that is FS-13 <c>OPEN-30</c>, because neither
    /// RUBRIC §8 nor FS-13 §2.5 says how the clause is evidenced from the report side. The
    /// implemented fallback rests on FS-06 §1's own reporting contract: a family reaches
    /// <c>fonts.missing</c> only when the conversion "resolved it only by step 5/6", which is a
    /// resolution whose <c>UsedFamily != Requested.Family</c> — and that same sentence requires such
    /// a resolution to append a <c>fonts.substitutions</c> row. So a family on one list and not the
    /// other is a substitution the report performed and did not declare, which is the failure §2.5
    /// calls "absence".</para>
    /// <para><strong>What it cannot see is stated rather than implied:</strong> a substitution that
    /// left no trace in the report at all is invisible to any reader of that report, and closing
    /// that needs an independent list of the families the workbook requested. <c>OPEN-30</c> carries
    /// it.</para>
    /// <para>Compared ordinally, though FS-06 §3 matches a family case-insensitively against its
    /// substitution table: both lists here come out of one engine's one resolution record, so a case
    /// difference between them is the engine disagreeing with itself and not a lookup this side may
    /// smooth over.</para>
    /// </remarks>
    private static IEnumerable<HonestFlaggingMiss> SubstitutionMisses(CompatReportFacts report)
    {
        var declared = report.Substitutions
            .Select(substitution => substitution.Requested)
            .ToHashSet(StringComparer.Ordinal);

        foreach (string family in report.MissingFonts.Where(family => !declared.Contains(family)))
        {
            yield return new HonestFlaggingMiss(
                Substitution(family),
                "the report lists the family under fonts.missing and declares no substitution for it"
                    + " — FS-06 §1 appends a family there only when the conversion resolved it by"
                    + " fallback, which is a substitution");
        }
    }

    /// <summary>
    /// How an undeclared substitution names itself in HRN012's <c>{featureId}</c> slot.
    /// </summary>
    /// <param name="family">The requested family.</param>
    /// <returns>The subject.</returns>
    /// <remarks>
    /// FS-13's Warning-codes table gives the whole of RUBRIC §8 one code and its template one slot,
    /// named for the arm that has a feature id. The slot's sentence is "… not reported in compat
    /// report of {id}", and what was not reported here is the record — so the record is what the
    /// slot carries, spelled as the path to it. FS-13 <c>OPEN-30</c> is where a template or a code
    /// of its own would be decided.
    /// </remarks>
    private static string Substitution(string family) => "fonts.substitutions[requested=" + family + "]";

    /// <summary>One <c>features[]</c> entry, for a reason clause.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Its status and count.</returns>
    private static string Describe(ReportedFeature entry) => string.Create(
        CultureInfo.InvariantCulture,
        $"status '{entry.Status}' count {entry.Count}");
}
