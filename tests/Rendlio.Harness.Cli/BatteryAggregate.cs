using System.Globalization;
using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.Cli;

/// <summary>One scored handle, as FS-13 §1.8's aggregate reads it back off the run tree.</summary>
/// <param name="Profile">The FS-13 §2.5 profile whose directory it was found under.</param>
/// <param name="Score">The <c>score.json</c>, already accepted by <c>ScoreSchema</c>.</param>
/// <param name="Report">
/// The compat report the render wrote, or null where it wrote none. Null and
/// <see cref="CompatReportFacts.Empty"/> are different claims here for the reason that type gives:
/// a report saying the run raised no warning is a measurement, and no report at all is the aggregate
/// having nothing to count.
/// </param>
internal sealed record BatteryScoredHandle(
    string Profile,
    ScoreSummary Score,
    CompatReportFacts? Report);

/// <summary>
/// FS-13 §1.8's aggregate: counts, and nothing that could identify a file.
/// </summary>
/// <remarks>
/// <para><strong>It composes and does not measure.</strong> Every number here is read off a document
/// some earlier step already wrote — the plan's census, the export's outcome, each
/// <c>score.json</c>'s verdict, each compat report's own lists — the discipline
/// <c>harness export-benchmarks</c> applies to §5, and for the same reason: a second judgement here
/// would be a second implementation of the rubric competing with the one the documents were written
/// under.</para>
/// <para><strong>Every histogram is by FILE and not by occurrence.</strong> A workbook that raised
/// one warning nine hundred times would otherwise be the whole aggregate, and the question §1.8's
/// aggregate answers is "how much of this population does the engine get wrong", which is a question
/// about files. The deduplication is per file and per code, stated once here and applied to all four
/// histograms.</para>
/// <para><strong>Order is ordinal everywhere a count does not decide it.</strong> Two aggregates of
/// one run have to be byte-identical, and a directory walk's order, a dictionary's insertion order
/// and a tie in a count are all things that would otherwise leak a host's behaviour into a committed
/// document.</para>
/// </remarks>
internal static class BatteryAggregate
{
    /// <summary>
    /// What FS-13 §1.8's <c>C-RENDER-FAIL</c> split writes for the arm that states no exit code.
    /// </summary>
    /// <remarks>
    /// §3 step 2's rasterisation failure carries a <c>C-RENDER-FAIL</c> whose detail names the
    /// document that would not rasterise — there is no exit code, the engine having returned. Counted
    /// under its own label rather than folded into an exit code it did not have: an aggregate that
    /// attributed those files to exit 5 would be inventing a reading of the engine.
    /// </remarks>
    internal const string UnstatedExit = "(no exit code stated)";

    /// <summary>How many construct classes FS-13 §1.8's "top failing" list carries.</summary>
    internal const int TopConstructs = 25;

    /// <summary>Composes one run's aggregate.</summary>
    /// <param name="plan">The run's plan — the population census and the sample's parameters.</param>
    /// <param name="export">What the rig did with each handle.</param>
    /// <param name="scored">Every scored handle the run tree holds, in any order.</param>
    /// <returns>The aggregate.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static BatteryAggregateDocument Compose(
        BatteryPlanDocument plan,
        BatteryExportDocument export,
        IReadOnlyList<BatteryScoredHandle> scored)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(export);
        ArgumentNullException.ThrowIfNull(scored);

        return new BatteryAggregateDocument(
            BatteryDocuments.SchemaVersion,
            plan.Dataset,
            plan.RunId,
            plan.Enumerated,
            plan.Classes,
            plan.InScope,
            plan.MacroExcluded,
            plan.Sample,
            plan.Seed,
            plan.ScreenedOut,
            export.Opened,
            export.Refused,
            export.Hrn001,
            [
                .. scored
                    .GroupBy(handle => handle.Profile, StringComparer.Ordinal)
                    .OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => Profile(group.Key, [.. group])),
            ]);
    }

    /// <summary>One profile's half of the aggregate.</summary>
    private static BatteryProfileAggregate Profile(
        string profile,
        IReadOnlyList<BatteryScoredHandle> handles)
    {
        int acceptable = handles.Count(handle => handle.Score.Verdict.Acceptable);

        return new BatteryProfileAggregate(
            profile,
            handles.Count,
            new BatteryBands(
                handles.Count(handle => handle.Score.Verdict.Band == 'A'),
                handles.Count(handle => handle.Score.Verdict.Band == 'B'),
                handles.Count(handle => handle.Score.Verdict.Band == 'C'),
                handles.Count(handle => handle.Score.Verdict.Band == 'D')),

            // Null over an empty population and never 100: a profile that scored nothing has not
            // found everything acceptable. BenchmarkAggregation.Percentage is the one place that rule
            // is written, so §1.8's aggregate and §5's cannot round differently.
            BenchmarkAggregation.Percentage(acceptable, handles.Count),
            Histogram(handles.Select(handle =>
                handle.Score.Findings.Select(finding => finding.Code))),
            ExitCodes(handles),
            Histogram(handles.Select(handle =>
                handle.Report?.WarningCodes ?? [])),
            Constructs(handles));
    }

    /// <summary>
    /// FS-13 §1.8's <c>C-RENDER-FAIL</c> split, by the engine exit code each file's finding states.
    /// </summary>
    /// <remarks>
    /// The exit code is parsed out of the finding's detail against
    /// <see cref="FindingCodes.RenderFailExitPrefix"/>, which is a constant precisely so that the two
    /// ends cannot drift — §3.1's <c>Finding</c> record has no field for an exit code and the detail
    /// is where step 1 puts it. A detail that does not open with that prefix is step 2's arm and is
    /// counted under <see cref="UnstatedExit"/>.
    /// </remarks>
    private static IReadOnlyList<BatteryExitCount> ExitCodes(IReadOnlyList<BatteryScoredHandle> handles)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (BatteryScoredHandle handle in handles)
        {
            // Per FILE, like every other histogram here: a file whose two render failures stated two
            // exit codes is one file in each bucket, and one file twice in neither.
            foreach (string exit in handle.Score.Findings
                .Where(finding => string.Equals(
                    finding.Code,
                    FindingCodes.RenderFail,
                    StringComparison.Ordinal))
                .Select(finding => Exit(finding.Detail))
                .Distinct(StringComparer.Ordinal))
            {
                counts[exit] = counts.GetValueOrDefault(exit) + 1;
            }
        }

        return
        [
            .. counts
                .OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new BatteryExitCount(pair.Key, pair.Value)),
        ];
    }

    /// <summary>The exit code a step-1 <c>C-RENDER-FAIL</c> detail states, or the unstated label.</summary>
    private static string Exit(string detail)
    {
        if (!detail.StartsWith(FindingCodes.RenderFailExitPrefix, StringComparison.Ordinal))
        {
            return UnstatedExit;
        }

        string rest = detail[FindingCodes.RenderFailExitPrefix.Length..];
        int digits = 0;
        while (digits < rest.Length && char.IsAsciiDigit(rest[digits]))
        {
            digits++;
        }

        return digits == 0 ? UnstatedExit : rest[..digits];
    }

    /// <summary>
    /// FS-13 §1.8's "top failing construct classes": the feature ids a compat report reported as
    /// anything other than rendered, by file count, top twenty-five.
    /// </summary>
    /// <remarks>
    /// <para>The three statuses are RUBRIC §8's <c>HonestlyFlagged</c> set, and using that set rather
    /// than a list of its own is the point: what §8 calls an honest flag is exactly what §1.8 calls a
    /// failing construct — the engine saying it did not render something. A file whose report carries
    /// no entry for a construct is not counted here, and that absence is §8's failure rather than
    /// this histogram's.</para>
    /// <para>Truncated by count and never by an arbitrary cut through a tie: the ordering is count
    /// descending then feature id ordinal, so the twenty-fifth row is decided by the data and not by
    /// which order a dictionary happened to enumerate.</para>
    /// </remarks>
    private static IReadOnlyList<BatteryCodeCount> Constructs(IReadOnlyList<BatteryScoredHandle> handles) =>
    [
        .. Histogram(handles.Select(handle => (handle.Report?.Features ?? [])
            .Where(feature => FeatureStatuses.HonestlyFlagged.Contains(
                feature.Status,
                StringComparer.Ordinal))
            .Select(feature => feature.Id)))
            .Take(TopConstructs),
    ];

    /// <summary>
    /// A file-count histogram: how many of the files carried each code at least once.
    /// </summary>
    /// <param name="perFile">One sequence of codes per file, in any order, with repeats allowed.</param>
    /// <returns>Counts, descending, ties ordinal by code.</returns>
    private static IReadOnlyList<BatteryCodeCount> Histogram(IEnumerable<IEnumerable<string>> perFile)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (IEnumerable<string> codes in perFile)
        {
            foreach (string code in codes.Distinct(StringComparer.Ordinal))
            {
                counts[code] = counts.GetValueOrDefault(code) + 1;
            }
        }

        return
        [
            .. counts
                .OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new BatteryCodeCount(pair.Key, pair.Value)),
        ];
    }

    /// <summary>The one-line summary a run prints to stdout, which is counts and nothing else.</summary>
    /// <param name="document">The aggregate.</param>
    /// <returns>The verdict lines, in order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    internal static IReadOnlyList<string> Lines(BatteryAggregateDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        List<string> lines =
        [
            document.Dataset + " run " + document.RunId + ": " + Count(document.Enumerated)
                + " enumerated, " + Count(document.InScope) + " in scope, "
                + Count(document.MacroExcluded) + " macro-excluded, "
                + Count(document.Sample) + " sampled under seed '" + document.Seed + "'.",
            "  " + Count(document.Opened) + " opened by Excel, " + Count(document.Refused)
                + " not opened (HRN021), " + Count(document.Hrn001) + " export failures (HRN001).",
        ];

        foreach (BatteryProfileAggregate profile in document.Profiles)
        {
            lines.Add(
                "  " + profile.Profile + ": " + Count(profile.Scored) + " scored, bands A/B/C/D "
                    + Numbers(profile.Bands) + ", acceptable "
                    + (profile.AcceptablePct is { } pct
                        ? pct.ToString("0.0", CultureInfo.InvariantCulture) + " %"
                        : "— (nothing scored)"));
        }

        return lines;
    }

    private static string Numbers(BatteryBands bands) =>
        string.Join(
            '/',
            new[] { bands.A, bands.B, bands.C, bands.D }
                .Select(value => value.ToString(CultureInfo.InvariantCulture)));

    private static string Count(int files) =>
        files == 1 ? "1 file" : files.ToString(CultureInfo.InvariantCulture) + " files";
}
