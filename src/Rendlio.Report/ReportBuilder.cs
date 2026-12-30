using System.Text.Json.Nodes;

namespace Rendlio.Report;

/// <summary>
/// The engine's honesty accumulator (FS-09 §6). One instance is threaded through every
/// pipeline stage; each stage records the outcome of a decision at the moment it makes it,
/// which is what makes "no silent approximation" enforceable rather than aspirational.
/// </summary>
/// <remarks>
/// <para>Thread-safe: stages may run concurrently, so every mutation and
/// <see cref="Build(ReportEnvelope)"/> itself take one lock. Contention is irrelevant next to
/// the work a stage does between calls.</para>
/// <para>Deterministic: nothing here reads the clock, the environment or a random source, and
/// output ordering is fixed by <see cref="Build(ReportEnvelope)"/> rather than by the order
/// stages happened to run in.</para>
/// </remarks>
public sealed class ReportBuilder
{
    /// <summary>How many locations one feature entry carries before truncation (FS-09 §2, §6).</summary>
    public const int MaxLocations = 20;

    /// <summary>
    /// How many warnings with one code and one severity a report lists (FS-09 §6). One entry more says how
    /// often it was raised.
    /// </summary>
    /// <remarks>
    /// A sheet of a million unreadable cells raises a million warnings of one kind. Kept whole, they take
    /// more memory than the workbook they are about, and nobody reads the second thousand.
    /// </remarks>
    public const int MaxWarningsPerCode = 1_000;

    private readonly object _gate = new();
    private readonly WarningMessageTable _messages;
    private readonly Dictionary<(string Id, FeatureStatus Status), FeatureAccumulator> _features = new();
    private readonly List<ReportWarning> _warnings = [];
    private readonly Dictionary<(string Code, WarningSeverity Severity), long> _raised = new();
    private readonly List<SheetEntry> _sheets = [];
    private readonly HashSet<FontSubstitution> _substitutions = [];
    private readonly HashSet<string> _missingFonts = new(StringComparer.Ordinal);

    /// <summary>Creates an accumulator that draws warning wording from <paramref name="messages"/>.</summary>
    /// <param name="messages">
    /// The composed message table for every module that may warn during this run. Pass
    /// <see cref="WarningMessageTable.Empty"/> only when the caller records no warnings at all.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> is null.</exception>
    public ReportBuilder(WarningMessageTable messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        _messages = messages;
    }

    /// <summary>
    /// The table this accumulator draws its warning wording from — the one it was built over.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For a stage that needs a <em>second</em> accumulator whose entries are not the run's: a
    /// measuring pass that runs a reporting sub-pass over cells another pass will run it over
    /// again would double every occurrence it records, so it hands the duplicates to an
    /// accumulator of its own and keeps only what it alone decides. FS-03 §3.2's auto-row-height
    /// pass is that shape — it measures a cell the §8 content pass then lays out — and
    /// <c>Rendlio.Layout</c>'s <c>AutoHeightCells</c> is the caller.
    /// </para>
    /// <para>
    /// Exposing the table rather than the union of every module's is what keeps the second
    /// accumulator's wording the first one's: a table assembled at the second call site is free to
    /// omit a code, and <see cref="WarningMessageTable.Format"/> refuses a code it does not carry —
    /// so a warning that only the measuring pass ever raised would throw rather than be dropped.
    /// </para>
    /// </remarks>
    public WarningMessageTable Messages => _messages;

    /// <summary>
    /// Records one occurrence of a feature. Occurrences sharing an
    /// <paramref name="featureId"/> and <paramref name="status"/> aggregate: the count rises
    /// and the location is appended while there is room (FS-09 §6).
    /// </summary>
    /// <param name="featureId">A generated <see cref="Features"/> constant. Analyzer RENDLIO003 enforces this at compile time.</param>
    /// <param name="status">What the engine did with this occurrence.</param>
    /// <param name="location">Where it was.</param>
    /// <param name="detail">
    /// The documented deviation, for <see cref="FeatureStatus.Approximated"/> and
    /// <see cref="FeatureStatus.Unsupported"/>. The first non-null detail for an aggregate wins,
    /// so a stage must not vary the wording per occurrence — vary the location instead.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="location"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="featureId"/> is not in <c>spec/features.yaml</c>. The runtime guard
    /// required by the enforcement chain: it covers paths RENDLIO003 cannot see.
    /// </exception>
    public void Add(
        [FeatureId] string featureId,
        FeatureStatus status,
        ReportLocation location,
        string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (!Features.IsRegistered(featureId))
        {
            throw new ArgumentException(
                $"Unknown feature id '{featureId}'. Register it in spec/features.yaml and run tools/gen-features.",
                nameof(featureId));
        }

        lock (_gate)
        {
            if (!_features.TryGetValue((featureId, status), out FeatureAccumulator? accumulator))
            {
                accumulator = new FeatureAccumulator();
                _features.Add((featureId, status), accumulator);
            }

            accumulator.Record(location, detail);
        }
    }

    /// <summary>
    /// Records a warning. The wording comes from the message table, never from the call site
    /// (FS-09 §6), so a code always reads the same way wherever it fires. Past
    /// <see cref="MaxWarningsPerCode"/> of one code and severity it is counted and not kept.
    /// </summary>
    /// <param name="code">Warning code from the owning FS module's table (FS-00 §8 ranges).</param>
    /// <param name="severity">Severity as judged at the decision point.</param>
    /// <param name="messageArgs">Template arguments in template order; empty when the template takes none.</param>
    /// <param name="location">Where it happened, or <see langword="null"/> when workbook-wide.</param>
    /// <exception cref="ArgumentNullException"><paramref name="messageArgs"/> is null.</exception>
    /// <exception cref="ArgumentException">The code is unknown to the message table.</exception>
    public void Warn(
        string code,
        WarningSeverity severity,
        IReadOnlyList<object?> messageArgs,
        ReportLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(messageArgs);
        lock (_gate)
        {
            long raised = _raised.GetValueOrDefault((code, severity)) + 1;
            if (raised <= MaxWarningsPerCode)
            {
                _warnings.Add(new ReportWarning(code, severity, _messages.Format(code, messageArgs), location));
            }

            _raised[(code, severity)] = raised;
        }
    }

    /// <summary>Records a sheet and whether it contributed pages.</summary>
    /// <param name="sheet">The sheet entry.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is null.</exception>
    public void AddSheet(SheetEntry sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        lock (_gate)
        {
            _sheets.Add(sheet);
        }
    }

    /// <summary>Records a font substitution. Identical substitutions collapse into one entry.</summary>
    /// <param name="substitution">The substitution.</param>
    /// <exception cref="ArgumentNullException"><paramref name="substitution"/> is null.</exception>
    public void AddFontSubstitution(FontSubstitution substitution)
    {
        ArgumentNullException.ThrowIfNull(substitution);
        lock (_gate)
        {
            _substitutions.Add(substitution);
        }
    }

    /// <summary>Records a font family that was not available at all.</summary>
    /// <param name="family">The requested font family.</param>
    /// <exception cref="ArgumentException"><paramref name="family"/> is null or empty.</exception>
    public void AddMissingFont(string family)
    {
        ArgumentException.ThrowIfNullOrEmpty(family);
        lock (_gate)
        {
            _missingFonts.Add(family);
        }
    }

    /// <summary>
    /// Seals the accumulated facts into a report: applies the convert-mode filter, the FS-09 §4
    /// status ladder and the FS-09 §6 ordering rules. The accumulator is left untouched, so
    /// building twice from the same state yields equal reports.
    /// </summary>
    /// <param name="envelope">What the caller knows at the end of the run.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="envelope"/> is null.</exception>
    public CompatibilityReport Build(ReportEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        lock (_gate)
        {
            // Convert-mode reports list only deviations (FS-09 §3): a faithful render is the
            // contract, so saying so for every feature would bury the entries that matter.
            bool keepRendered = envelope.Mode == ReportMode.Diagnose;
            List<FeatureEntry> features =
            [
                .. _features
                    .Where(pair => keepRendered || pair.Key.Status != FeatureStatus.Rendered)
                    .OrderBy(pair => pair.Key.Id, StringComparer.Ordinal)
                    .ThenBy(pair => pair.Key.Status)
                    .Select(pair => pair.Value.ToEntry(pair.Key.Id, pair.Key.Status)),
            ];

            // The ladder reads every recorded occurrence, including rendered ones the convert
            // filter just dropped — the verdict must not depend on what the report displays.
            bool hasUnsupported = _features.Keys.Any(static key => key.Status == FeatureStatus.Unsupported);
            bool hasApproximated = _features.Keys.Any(static key => key.Status == FeatureStatus.Approximated);

            // §4's severity floor. `info` entries are facts about the run — a substituted font,
            // a built-in format's canonical code — and never move the verdict; `warn` and
            // `error` do. Counting the array instead would make every warning a deviation, which
            // is what kept a faithful conversion of an ordinary workbook at exit 1.
            bool hasBlockingWarnings = _warnings.Any(static w => w.Severity >= WarningSeverity.Warn);
            ReportStatus status = ReportStatusLadder.Resolve(
                envelope.Terminal,
                hasUnsupported,
                hasApproximated,
                hasBlockingWarnings);

            return new CompatibilityReport(
                envelope.Engine,
                envelope.Input,
                (JsonObject)envelope.Options.DeepClone(),
                envelope.Mode,
                new ConversionResult(status, status.ToExitCode()),
                envelope.PageCount,
                [.. _sheets.OrderBy(static s => s.Index).ThenBy(static s => s.Name, StringComparer.Ordinal)],
                features,
                BuildFonts(),
                envelope.Formulas,
                OrderWarnings(),
                envelope.Timings);
        }
    }

    private FontReport BuildFonts() => new(
        [.. _substitutions
            .OrderBy(static s => s.Requested, StringComparer.Ordinal)
            .ThenBy(static s => s.Used, StringComparer.Ordinal)
            .ThenBy(static s => s.Reason)],
        [.. _missingFonts.OrderBy(static f => f, StringComparer.Ordinal)]);

    // FS-09 §6, the engine's one ordering rule (FS-01 OPEN-36): severity descending, then code,
    // then location — ordinal by (sheet, ref, objectId), an absent one first. OrderBy is a stable
    // sort, so warnings that tie on all three keep the order the pipeline recorded them in. The entry
    // that says how often a code was raised states no place, so it stands before the ones it is about.
    private List<ReportWarning> OrderWarnings() =>
    [
        .. _raised
            .Where(static pair => pair.Value > MaxWarningsPerCode)
            .Select(static pair => new ReportWarning(
                pair.Key.Code,
                pair.Key.Severity,
                FormattableString.Invariant(
                    $"This warning was raised {pair.Value} times; the first {MaxWarningsPerCode} are listed."),
                Location: null))
            .Concat(_warnings)
            .OrderByDescending(static w => w.Severity)
            .ThenBy(static w => w.Code, StringComparer.Ordinal)
            .ThenBy(static w => w.Location, ReportLocationComparer.Instance),
    ];

    private sealed class FeatureAccumulator
    {
        private readonly List<ReportLocation> _locations = [];
        private int _count;
        private bool _truncated;
        private string? _detail;

        internal void Record(ReportLocation location, string? detail)
        {
            _count++;
            _detail ??= detail;
            if (_locations.Count < MaxLocations)
            {
                _locations.Add(location);
            }
            else
            {
                _truncated = true;
            }
        }

        // Their ORDER in the output is FS-09 §6's ordinal (sheet, ref, objectId), which FS-01
        // OPEN-36 made the engine's one rule. Which 20 are RETAINED still follows §6's wording
        // ("appends locations up to 20"), i.e. recording order — the half FS-09 OPEN-3 keeps open.
        internal FeatureEntry ToEntry(string id, FeatureStatus status) => new(
            id,
            status,
            _count,
            [.. _locations.Order(ReportLocationComparer.Instance)],
            _truncated,
            _detail);
    }
}
